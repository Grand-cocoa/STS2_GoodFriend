using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Enchantments;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace GoodFriend;

/// <summary>跟随牌实例保存的事件属性。合影标签和失物复制品可以共存，也可以与附魔共存。</summary>
internal static class EventCardMarks
{
    private const string SaveKey = nameof(FriendCard.GfEventFlags);
    private static readonly ConditionalWeakTable<CardModel, StrongBox<EventMark>> OtherCards = new();

    private static EventMark Read(CardModel card)
    {
        if (card is FriendCard own) return (EventMark)own.GfEventFlags;
        return OtherCards.TryGetValue(card, out var box) ? box.Value : EventMark.None;
    }

    private static void Write(CardModel card, EventMark marks)
    {
        if (card is FriendCard own) own.GfEventFlags = (int)marks;
        else OtherCards.GetOrCreateValue(card).Value = marks;
    }

    internal static bool IsRecorded(CardModel card) => (Read(card) & EventMark.Recorded) != 0;
    internal static void Record(CardModel card) => Write(card, Read(card) | EventMark.Recorded);
    internal static LocString RecordedLabel => new("cards", "GF_RECORDED.title");
    internal static IHoverTip RecordedTip() => new HoverTip(RecordedLabel, new LocString("cards", "GF_RECORDED.description"));

    internal static bool IsAged(CardModel card) => (Read(card) & EventMark.Duplicate) != 0;
    internal static bool TryGetWear(CardModel card, out int texture, out int defect) =>
        AgedCardRules.TryGetWear(Read(card), out texture, out defect);
    internal static LocString AgedLabel => new("cards", "GF_AGED.title");

    // 沿用原牌的能量图标，跨角色认领时也使用牌面对应的颜色。
    internal static IHoverTip AgedTip(CardModel card)
    {
        var description = new LocString("cards", "GF_AGED.description");
        description.Add("energyPrefix", EnergyIconHelper.GetPrefix(card));
        return new HoverTip(AgedLabel, description);
    }

    internal static void MarkDuplicate(CardModel card)
    {
        var run = card.RunState;
        var current = Read(card);
        var aged = AgedCardRules.Mark(current, run?.Rng.Seed ?? 0, run?.TotalFloor ?? 0,
            run?.GetPlayerSlotIndex(card.Owner) ?? 0, card.Id.Entry);
        if (aged == current) return;
        Write(card, aged);
        ApplyRestrictions(card);
    }

    // 部分牌升级会移除原生的虚无或消耗。只补本牌缺失的关键词，不把战斗中的临时效果写到牌上。
    internal static void EnsureKeywords(CardModel card)
    {
        var keywords = card.GetKeywordsWithSources(KeywordSources.Local);
        if (!keywords.Contains(CardKeyword.Ethereal)) card.AddKeyword(CardKeyword.Ethereal);
        if (!keywords.Contains(CardKeyword.Exhaust)) card.AddKeyword(CardKeyword.Exhaust);
    }

    // 只在初次生成、读档或降级重建基础费用后调用。临时减费仍由原版在基础费用之上结算。
    internal static void ApplyRestrictions(CardModel card)
    {
        EnsureKeywords(card);
        int cost = card.EnergyCost.GetWithModifiers(CostModifiers.None);
        int agedCost = AgedCardRules.BaseCost(cost, card.EnergyCost.CostsX, card.Enchantment is TezcatarasEmber);
        if (agedCost != cost) card.EnergyCost.SetCustomBaseCost(agedCost);
    }

    // 原版卡牌无法声明模组字段。只为带标记的实例扩展原版属性包，保留已有属性。
    internal static void Save(CardModel card, SerializableCard save)
    {
        if (card is FriendCard || Read(card) == EventMark.None) return;
        save.Props ??= new SavedProperties();
        save.Props.ints ??= [];
        save.Props.ints.Add(new SavedProperties.SavedProperty<int>(SaveKey, (int)Read(card)));
    }

    internal static void Restore(SerializableCard save, CardModel card)
    {
        int flags = save.Props?.ints?.FirstOrDefault(p => p.name == SaveKey).value ?? 0;
        if (flags == 0) return;
        Write(card, (EventMark)flags);
        // 存档只保存升级和附魔，等两者恢复完毕后再恢复复制品的限制。
        if (((EventMark)flags & EventMark.Duplicate) != 0) ApplyRestrictions(card);
    }

    internal static void LinkClone(CardModel source, CardModel copy)
    {
        // 原版深拷贝已经保留关键词和费用，不能在进入战斗、预览时再次加费。
        if (OtherCards.TryGetValue(source, out var box)) Write(copy, box.Value);
    }
}

/// <summary>原版降级会重建等级和附魔，等两者恢复后再按老旧规则结算费用。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.DowngradeInternal))]
internal static class AgedCardDowngrade
{
    private static void Postfix(CardModel __instance)
    {
        if (EventCardMarks.IsAged(__instance)) EventCardMarks.ApplyRestrictions(__instance);
    }
}

/// <summary>原版直接在当前费用上应用升级差额，保留既有加费，只需检查关键词。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.UpgradeInternal))]
internal static class AgedCardUpgrade
{
    private static void Postfix(CardModel __instance)
    {
        if (EventCardMarks.IsAged(__instance)) EventCardMarks.EnsureKeywords(__instance);
    }
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.ToSerializable))]
internal static class EventCardSave
{
    private static void Postfix(CardModel __instance, SerializableCard __result) => EventCardMarks.Save(__instance, __result);
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.FromSerializable))]
internal static class EventCardLoad
{
    private static void Postfix(SerializableCard save, CardModel __result) => EventCardMarks.Restore(save, __result);
}

[HarmonyPatch(typeof(AbstractModel), nameof(AbstractModel.MutableClone))]
internal static class EventCardClone
{
    private static void Postfix(AbstractModel __instance, AbstractModel __result)
    {
        if (__instance is CardModel source && __result is CardModel copy)
            EventCardMarks.LinkClone(source, copy);
    }
}
