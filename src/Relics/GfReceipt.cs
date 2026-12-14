using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace GoodFriend;

/// <summary>一张小票在本店依次经历待购物、队友可用和已核销。失败或取消的交易不会进入成功钩子。</summary>
public sealed class GfReceipt : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Common;

    public override Task BeforeRoomEntered(AbstractRoom room)
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }

    internal static GfReceipt? Available(Player buyer)
    {
        if (buyer.RunState.CurrentRoom is not MerchantRoom || buyer.RunState.GameMode == GameMode.Blitz) return null;
        foreach (var player in buyer.RunState.Players)
            if (player != buyer && player.GetRelic<GfReceipt>() is { Status: RelicStatus.Active, IsMelted: false } receipt)
                return receipt;
        return null;
    }

    public override Task AfterItemPurchased(Player player, MerchantEntry itemPurchased, int goldSpent)
    {
        if (player.RunState.CurrentRoom is not MerchantRoom || player.RunState.GameMode == GameMode.Blitz)
            return Task.CompletedTask;
        if (player == Owner && Status == RelicStatus.Normal)
            Status = RelicStatus.Active;
        else if (player != Owner && Status == RelicStatus.Active)
            Status = RelicStatus.Disabled;
        else return Task.CompletedTask;

        Flash();
        // 只刷新本机货架，其他客户端也会收到同一笔成功交易。
        var shop = RunManager.Instance.MerchantSynchronizer;
        if (shop != null)
            foreach (var entry in shop.GetLocalInventory().AllEntries)
                entry.OnMerchantInventoryUpdated();
        return Task.CompletedTask;
    }

    internal static void ShowDiscount(NMerchantSlot slot)
    {
        if (slot.Entry is { IsStocked: true } entry && Available(entry.Player) != null)
            slot.GetNode<Control>("%CostLabel").Modulate = StsColors.green;
    }
}

/// <summary>折扣按原版结算完其他价格修正后的整数标价计算，支付和展示读取同一价格。</summary>
[HarmonyPatch(typeof(MerchantEntry), nameof(MerchantEntry.Cost), MethodType.Getter)]
internal static class ReceiptPrice
{
    private static void Postfix(MerchantEntry __instance, ref int __result)
    {
        if (GfReceipt.Available(__instance.Player) != null)
            __result = FriendRules.DiscountedPrice(__result);
    }
}

// 四种商品在各自的刷新末尾都会重设颜色，因此分别在它们完成后标出优惠价。
[HarmonyPatch(typeof(NMerchantCard), "UpdateVisual")]
internal static class ReceiptCardColor
{
    private static void Postfix(NMerchantCard __instance) => GfReceipt.ShowDiscount(__instance);
}

[HarmonyPatch(typeof(NMerchantRelic), "UpdateVisual")]
internal static class ReceiptRelicColor
{
    private static void Postfix(NMerchantRelic __instance) => GfReceipt.ShowDiscount(__instance);
}

[HarmonyPatch(typeof(NMerchantPotion), "UpdateVisual")]
internal static class ReceiptPotionColor
{
    private static void Postfix(NMerchantPotion __instance) => GfReceipt.ShowDiscount(__instance);
}

[HarmonyPatch(typeof(NMerchantCardRemoval), "UpdateVisual")]
internal static class ReceiptRemovalColor
{
    private static void Postfix(NMerchantCardRemoval __instance) => GfReceipt.ShowDiscount(__instance);
}
