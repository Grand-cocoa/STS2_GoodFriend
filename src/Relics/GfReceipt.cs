using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;

namespace GoodFriend;

/// <summary>本店首次购物后给每位队友各发一次优惠。小票变灰只表示本店已发放。</summary>
public sealed class GfReceipt : FriendRelic
{
    private static readonly Action<NMerchantSlot> UpdateSlot =
        AccessTools.Method(typeof(NMerchantSlot), "UpdateVisual").CreateDelegate<Action<NMerchantSlot>>();

    public override RelicRarity Rarity => RelicRarity.Common;

    // 闪电商店按选择次数结算，无法抵扣金币，抽取遗物时就排除小票。
    protected override bool IsAllowedInternal(IRunState runState) =>
        base.IsAllowedInternal(runState) && runState.GameMode != GameMode.Blitz;

    public override Task BeforeRoomEntered(AbstractRoom room)
    {
        Status = RelicStatus.Normal;
        return Task.CompletedTask;
    }

    internal void Issue()
    {
        Status = RelicStatus.Disabled;
        Flash();
    }

    // 只更新标价和颜色。刷新整份库存会再次触发原版卡牌生成修饰。
    internal static void RefreshPrices()
    {
        if (NRun.Instance?.MerchantRoom?.Inventory is not { } inventory) return;
        foreach (var slot in inventory.GetAllSlots())
            if (slot.Entry is { IsStocked: true }) UpdateSlot(slot);
    }

    internal static void ShowDiscount(NMerchantSlot slot)
    {
        if (slot.Entry is { IsStocked: true } entry && ReceiptOrders.DiscountApplies(entry))
            slot.GetNode<Control>("%CostLabel").Modulate = StsColors.green;
    }
}

/// <summary>折扣按原版结算完其他价格修正后的整数标价计算，支付和展示读取同一价格。</summary>
[HarmonyPatch(typeof(MerchantEntry), nameof(MerchantEntry.Cost), MethodType.Getter)]
internal static class ReceiptPrice
{
    private static void Postfix(MerchantEntry __instance, ref int __result)
    {
        if (ReceiptOrders.DiscountApplies(__instance))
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
