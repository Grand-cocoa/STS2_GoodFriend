// 将事件和战斗标记接入原版卡牌正文、悬停提示和预览界面。
using System.Reflection.Emit;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.HoverTips;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.TestSupport;

namespace GoodFriend;

/// <summary>共享代行和回收的标签追加、手牌刷新及预览副本关联逻辑。</summary>
internal static class KeyboardCardView
{
    /// <summary>原版先完成关键词、费用、附魔和侵蚀说明，再追加各项标签。</summary>
    internal static void AppendLabel(CardModel card, ref string text)
    {
        if (EventCardMarks.IsAged(card))
            AppendGoldLabel(EventCardMarks.AgedLabel.GetFormattedText(), ref text);
        if (EventCardMarks.IsRecorded(card))
            AppendGoldLabel(EventCardMarks.RecordedLabel.GetFormattedText(), ref text);
        if (KeyboardMark.Find(card) is { } keyboard)
            AppendGoldLabel(keyboard.Label.GetFormattedText(), ref text);
        if (ScrapMark.Find(card) != null)
            AppendGoldLabel(ScrapMark.Label.GetFormattedText(), ref text);
    }

    private static void AppendGoldLabel(string label, ref string text)
    {
        var formatted = $"[gold]{label}[/gold]";
        text = string.IsNullOrEmpty(text) ? formatted : text + "\n" + formatted;
    }

    internal static void RefreshHand(CardModel card)
    {
        try
        {
            if (TestMode.IsOn || NonInteractiveMode.IsActive || card.Pile?.Type != PileType.Hand) return;
            var hand = NCombatRoom.Instance?.Ui?.Hand;
            if (hand?.GetCardHolder(card) is not NHandCardHolder holder) return;
            holder.UpdateCard();
            if (hand.FocusedHolder != holder) return;
            NHoverTipSet.Remove(holder);
            NHoverTipSet.CreateAndShow(holder, card.HoverTips)?.SetAlignmentForCardHolder(holder);
        }
        catch (Exception error)
        {
            Log.Warn($"[GoodFriend] 刷新代行或回收提示失败：{error}");
        }
    }

    /// <summary>原版详情和网格共用一次显示克隆，各玩法分别把实牌上的标记关联到这张预览牌。</summary>
    private static AbstractModel CloneForDisplay(AbstractModel original)
    {
        var preview = original.MutableClone();
        if (original is CardModel card && preview is CardModel display)
        {
            KeyboardMark.LinkDisplay(card, display);
            ScrapMark.LinkDisplay(card, display);
        }
        return preview;
    }

    /// <summary>仅替换两个预览界面各自的模型克隆调用，让显示副本沿用实牌的代行和回收提示。</summary>
    internal static IEnumerable<CodeInstruction> LinkPreview(IEnumerable<CodeInstruction> instructions)
    {
        var clone = AccessTools.Method(typeof(AbstractModel), nameof(AbstractModel.MutableClone));
        var displayClone = AccessTools.Method(typeof(KeyboardCardView), nameof(CloneForDisplay));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(clone))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = displayClone;
            }
            yield return instruction;
        }
    }
}

/// <summary>补充卡牌在对应牌堆中的代行和回收说明。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.GetDescriptionForPile), typeof(PileType), typeof(Creature))]
internal static class KeyboardCardDescription
{
    private static void Postfix(CardModel __instance, ref string __result) => KeyboardCardView.AppendLabel(__instance, ref __result);
}

/// <summary>在卡牌升级预览的正文中显示当前代行和回收标签。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.GetDescriptionForUpgradePreview))]
internal static class KeyboardUpgradeDescription
{
    private static void Postfix(CardModel __instance, ref string __result) => KeyboardCardView.AppendLabel(__instance, ref __result);
}

/// <summary>向原版卡牌悬停提示追加事件和战斗标记的规则说明。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.HoverTips), MethodType.Getter)]
internal static class KeyboardCardHover
{
    private static void Postfix(CardModel __instance, ref IEnumerable<IHoverTip> __result)
    {
        if (EventCardMarks.IsAged(__instance))
            __result = __result.Append(EventCardMarks.AgedTip(__instance));
        if (EventCardMarks.IsRecorded(__instance))
            __result = __result.Append(EventCardMarks.RecordedTip());
        if (KeyboardMark.Find(__instance) is { } mark)
            __result = __result.Append(KeyboardMark.Hover(mark.Upgraded, mark.Sender));
        if (ScrapMark.Find(__instance) is { } scrap)
            __result = __result.Concat(scrap.HoverTips);
    }
}

/// <summary>在卡牌详情界面中将展示副本关联到实牌的代行和回收标记。</summary>
[HarmonyPatch(typeof(NInspectCardScreen), "UpdateCardDisplay")]
internal static class KeyboardInspectPreview
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
        KeyboardCardView.LinkPreview(instructions);
}

/// <summary>为具有回收标记的展示副本补充虚无关键词，使详情正文和原版虚无提示同步。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.Keywords), MethodType.Getter)]
internal static class ScrapPreviewKeywords
{
    private static void Postfix(CardModel __instance, ref IReadOnlySet<CardKeyword> __result)
    {
        if (!__result.Contains(CardKeyword.Ethereal) && ScrapMark.PreviewHasEthereal(__instance))
            __result = new HashSet<CardKeyword>(__result) { CardKeyword.Ethereal };
    }
}

/// <summary>在卡牌网格中将展示副本关联到实牌的代行和回收标记。</summary>
[HarmonyPatch(typeof(NGridCardHolder), "UpdateCardModel")]
internal static class KeyboardGridPreview
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
        KeyboardCardView.LinkPreview(instructions);
}
