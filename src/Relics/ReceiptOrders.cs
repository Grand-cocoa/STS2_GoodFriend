using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Gold;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace GoodFriend;

/// <summary>每间商店独立记账。只同步买家本次是否使用优惠，不让队友互相等待选牌。</summary>
internal sealed class ReceiptOrders(MerchantSynchronizer merchant)
{
    private static ReceiptOrders? _current;
    private readonly MerchantSynchronizer _shop = merchant;
    private readonly ReceiptDiscounts _discounts = new();
    private readonly Dictionary<MerchantEntry, bool> _purchases = [];
    private readonly Dictionary<ulong, SemaphoreSlim> _buyers = [];

    // 只传递这一笔的决定，保留原版购买消息中的商品编号和原有结构。
    private enum Payment { Regular = 0, Discounted = 1 }

    // 进店时不按初始货架筛选，补货后买到的小票也能在本店首次发放。
    internal static void Begin(MerchantSynchronizer merchant)
    {
        _current = null;
        if (RunManager.Instance.NetService?.Type is not (NetGameType.Host or NetGameType.Client)) return;
        var local = merchant.GetLocalInventory();
        if (!local.IsBlitzShop && local.Player.RunState.GameMode != GameMode.Blitz)
            _current = new ReceiptOrders(merchant);
    }

    internal static void Close() => _current = null;

    // 货架只读次数。订单执行期间，验资、扣款和购买记录共用买家同步的决定。
    internal static bool DiscountApplies(MerchantEntry entry) =>
        _current is { } store && entry.Player.RunState.CurrentRoom is MerchantRoom &&
        (store._purchases.TryGetValue(entry, out var applies)
            ? applies : store._discounts.Remaining(entry.Player.NetId) > 0);

    internal static Task<bool>? Purchase(MerchantSynchronizer shop, Player buyer, uint entryId)
    {
        if (_current is not { } store || store._shop != shop || buyer.RunState.CurrentRoom is not MerchantRoom)
            return null;
        return store.Purchase(buyer, entryId);
    }

    /// <summary>原版选择编号按玩家递增，即使不同玩家的消息先后颠倒，各端也能按同一价格结算。</summary>
    private async Task<bool> Decide(Player buyer)
    {
        var choices = RunManager.Instance.PlayerChoiceSynchronizer;
        uint id = choices.ReserveChoiceId(buyer);
        if (!LocalContext.IsMe(buyer))
            return (await choices.WaitForRemoteChoice(buyer, id)).AsIndex() == (int)Payment.Discounted;

        var payment = _discounts.Remaining(buyer.NetId) > 0 ? Payment.Discounted : Payment.Regular;
        choices.SyncLocalChoice(buyer, id, PlayerChoiceResult.FromIndex((int)payment));
        return payment == Payment.Discounted;
    }

    private async Task<bool> Purchase(Player buyer, uint entryId)
    {
        // 原版只在买家本机防止重复点击。慢端重放同一玩家连续买同一补货位时，
        // 必须等上一笔完成才能读取新商品。不同玩家各自处理，互不阻塞。
        if (!_buyers.TryGetValue(buyer.NetId, out var gate))
            _buyers.Add(buyer.NetId, gate = new SemaphoreSlim(1, 1));
        await gate.WaitAsync();
        try
        {
            if (_current != this) return false;
            var inventory = _shop.GetInventoryFor(buyer);
            var entry = inventory.AllEntries.FirstOrDefault(item => item.Id == entryId);
            return entry != null && await Pay(inventory, entry, entryId);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<bool> Pay(MerchantInventory inventory, MerchantEntry entry, uint entryId)
    {
        var buyer = entry.Player;
        bool applies = await Decide(buyer);
        if (_current != this) return false;
        _purchases[entry] = applies;
        bool refresh = false;
        try
        {
            bool success = await inventory.TryPurchaseEntryWithIdUnsynchronized(entryId);
            if (!success || _current != this) return success;

            // 购入遗物后再检查买家本人，涵盖买下小票的这笔交易，包括补货后才出现的小票。
            var receipt = buyer.GetRelic<GfReceipt>();
            bool issue = receipt is { IsMelted: false, Status: RelicStatus.Normal };
            bool used = _purchases[entry];
            _discounts.Complete(buyer.NetId, success, used, issue);
            refresh = LocalContext.IsMe(buyer) ? used : issue;
            if (issue) receipt!.Issue();
            return true;
        }
        finally
        {
            _purchases.Remove(entry);
            // 选牌期间收到了新优惠，即使取消，也要把原来锁住的价格恢复为当前优惠价。
            if (_current == this && (refresh || (LocalContext.IsMe(buyer) && applies != DiscountApplies(entry))))
                GfReceipt.RefreshPrices();
        }
    }

    // 进入删牌界面时已有的优惠不会被队友消耗，只有按原价进入时才需要在确认后重新判断。
    internal static Task<(bool, int)>? RemoveAtConfirmation(MerchantCardRemovalEntry entry, bool cancelable) =>
        _current is { } store && store._purchases.TryGetValue(entry, out bool discounted) && !discounted
            ? store.RemoveCard(entry, cancelable) : null;

    private async Task<(bool, int)> RemoveCard(MerchantCardRemovalEntry entry, bool cancelable)
    {
        var buyer = entry.Player;
        var prefs = new CardSelectorPrefs(CardSelectorPrefs.RemoveSelectionPrompt, 1)
        {
            Cancelable = cancelable,
            RequireManualConfirmation = true
        };
        var card = (await CardSelectCmd.FromDeckForRemoval(buyer, prefs)).FirstOrDefault();
        if (card == null || _current != this) return (false, 0);

        // 原版在选牌前就记下价格。改在确认后、实际移牌前取价，避免移牌期间再收到的优惠影响本单。
        _purchases[entry] = await Decide(buyer);
        if (_current != this) return (false, 0);
        int cost = entry.Cost;
        await CardPileCmd.RemoveFromDeck(card);
        buyer.ExtraFields.CardShopRemovalsUsed++;
        await PlayerCmd.LoseGold(cost, buyer, GoldLossType.Spent);
        entry.SetUsed();
        if (LocalContext.IsMe(buyer)) NRun.Instance?.MerchantRoom?.Inventory.OnCardRemovalUsed();
        return (true, cost);
    }
}

[HarmonyPatch(typeof(MerchantSynchronizer), nameof(MerchantSynchronizer.OnMerchantEntered))]
internal static class ReceiptEnter
{
    private static void Postfix(MerchantSynchronizer __instance) => ReceiptOrders.Begin(__instance);
}

[HarmonyPatch(typeof(MerchantSynchronizer), "PurchaseEntry")]
internal static class ReceiptPurchase
{
    private static bool Prefix(MerchantSynchronizer __instance, Player player, uint entryId, ref Task<bool> __result)
    {
        var purchase = ReceiptOrders.Purchase(__instance, player, entryId);
        if (purchase == null) return true;
        __result = purchase;
        return false;
    }
}

/// <summary>仅接管需要等选牌结果才能确定优惠的付费删牌，免费删牌和其他场景沿用原版。</summary>
[HarmonyPatch(typeof(MerchantCardRemovalEntry), "OnTryPurchaseInternal")]
internal static class ReceiptRemoval
{
    private static readonly AccessTools.FieldRef<MerchantCardRemovalEntry, bool> Cancelable =
        AccessTools.FieldRefAccess<MerchantCardRemovalEntry, bool>("_isCancelable");

    private static bool Prefix(MerchantCardRemovalEntry __instance, bool ignoreCost, ref Task<(bool, int)> __result)
    {
        if (ignoreCost || __instance.Used) return true;
        var removal = ReceiptOrders.RemoveAtConfirmation(__instance, Cancelable(__instance));
        if (removal == null) return true;
        __result = removal;
        return false;
    }
}

[HarmonyPatch(typeof(MerchantSynchronizer), nameof(MerchantSynchronizer.OnMerchantExited))]
internal static class ReceiptExit
{
    private static void Prefix() => ReceiptOrders.Close();
}

[HarmonyPatch(typeof(MerchantSynchronizer), nameof(MerchantSynchronizer.Dispose))]
internal static class ReceiptDispose
{
    private static void Prefix() => ReceiptOrders.Close();
}
