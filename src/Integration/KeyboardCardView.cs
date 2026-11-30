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

internal static class KeyboardCardView
{
    /// <summary>原版先完成费用、附魔和侵蚀说明，再给本回合的指定复制品追加代行文字。</summary>
    internal static void AppendLabel(CardModel card, ref string text)
    {
        if (KeyboardMark.Find(card) is not { } mark) return;
        var label = $"[gold]{mark.Label.GetFormattedText()}[/gold]";
        text = string.IsNullOrEmpty(text) ? label : text + "\n" + label;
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
            Log.Warn($"[GoodFriend] 刷新代行提示失败：{error}");
        }
    }

    /// <summary>仅替换两个预览界面各自的模型克隆调用，避免普通复制牌获得送牌奖励。</summary>
    internal static IEnumerable<CodeInstruction> LinkPreview(IEnumerable<CodeInstruction> instructions)
    {
        var clone = AccessTools.Method(typeof(AbstractModel), nameof(AbstractModel.MutableClone));
        var displayClone = AccessTools.Method(typeof(KeyboardMark), nameof(KeyboardMark.CloneForDisplay));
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

[HarmonyPatch(typeof(CardModel), nameof(CardModel.GetDescriptionForPile), typeof(PileType), typeof(Creature))]
internal static class KeyboardCardDescription
{
    private static void Postfix(CardModel __instance, ref string __result) => KeyboardCardView.AppendLabel(__instance, ref __result);
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.GetDescriptionForUpgradePreview))]
internal static class KeyboardUpgradeDescription
{
    private static void Postfix(CardModel __instance, ref string __result) => KeyboardCardView.AppendLabel(__instance, ref __result);
}

[HarmonyPatch(typeof(CardModel), nameof(CardModel.HoverTips), MethodType.Getter)]
internal static class KeyboardCardHover
{
    private static void Postfix(CardModel __instance, ref IEnumerable<IHoverTip> __result)
    {
        if (KeyboardMark.Find(__instance) is { } mark)
            __result = __result.Append(KeyboardMark.Hover(mark.Upgraded, mark.Sender));
    }
}

[HarmonyPatch(typeof(NInspectCardScreen), "UpdateCardDisplay")]
internal static class KeyboardInspectPreview
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
        KeyboardCardView.LinkPreview(instructions);
}

[HarmonyPatch(typeof(NGridCardHolder), "UpdateCardModel")]
internal static class KeyboardGridPreview
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) =>
        KeyboardCardView.LinkPreview(instructions);
}
