using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace GoodFriend;

/// <summary>跟随牌实例保存的事件属性。合影标签和失物复制品可以共存，也可以与附魔共存。</summary>
[Flags]
internal enum EventMark
{
    None = 0,
    Recorded = 1,
    Duplicate = 2
}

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

    internal static void MarkDuplicate(CardModel card)
    {
        if ((Read(card) & EventMark.Duplicate) != 0) return;
        Write(card, Read(card) | EventMark.Duplicate);
        ApplyRestrictions(card);
    }

    private static void ApplyRestrictions(CardModel card)
    {
        card.AddKeyword(CardKeyword.Ethereal);
        card.AddKeyword(CardKeyword.Exhaust);
        // 原版 X 费和不可打出的牌没有可加一的固定费用。
        int cost = card.EnergyCost.GetWithModifiers(CostModifiers.None);
        if (!card.EnergyCost.CostsX && cost >= 0) card.EnergyCost.SetCustomBaseCost(cost + 1);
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
