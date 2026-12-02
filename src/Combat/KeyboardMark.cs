using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;

namespace GoodFriend;

/// <summary>一张借出的攻击牌对应一份代行奖励。标记独立于卡牌自带的附魔、侵蚀和关键词。</summary>
internal sealed class KeyboardMark
{
    internal const int DrawCount = 1;
    internal const int BlockAmount = 4;
    private static readonly ConditionalWeakTable<CardModel, KeyboardMark> Marks = new();
    private readonly ICombatState? _battle;
    internal Player Sender { get; }
    internal Player Recipient { get; }
    internal CardModel Copy { get; }
    internal bool Upgraded { get; }
    private bool _active = true;

    internal KeyboardMark(Player sender, Player recipient, CardModel copy, bool upgraded)
    {
        Sender = sender;
        Recipient = recipient;
        Copy = copy;
        Upgraded = upgraded;
        _battle = recipient.Creature.CombatState;
        Marks.Add(copy, this);
    }

    internal static KeyboardMark? Find(CardModel card) =>
        Marks.TryGetValue(card, out var mark) && mark._active && mark._battle != null
            && ReferenceEquals(mark._battle, mark.Recipient.Creature.CombatState) ? mark : null;

    internal void End()
    {
        if (!_active) return;
        _active = false;
        Marks.Remove(Copy);
        KeyboardCardView.RefreshHand(Copy);
    }

    /// <summary>原版详情和网格的显示副本沿用实牌的代行和回收提示。</summary>
    internal static AbstractModel CloneForDisplay(AbstractModel original)
    {
        var preview = original.MutableClone();
        if (original is CardModel card && preview is CardModel display)
        {
            if (Find(card) is { } mark)
                Marks.Add(display, mark);
            ScrapMark.LinkDisplay(card, display);
        }
        return preview;
    }

    private static string TextKey(bool upgraded) => upgraded ? "GF_KEYBOARD.proxyPlus" : "GF_KEYBOARD.proxy";
    internal LocString Label => new("cards", TextKey(Upgraded) + ".title");

    internal static IHoverTip Hover(bool upgraded, Player? sender = null)
    {
        var key = TextKey(upgraded);
        var description = new LocString("cards", key + (sender == null ? ".giverDescription" : ".description"));
        description.Add(nameof(BlockAmount), BlockAmount);
        description.Add(nameof(DrawCount), DrawCount);
        if (sender != null)
            description.Add("SenderName", PlatformUtil.GetPlayerName(RunManager.Instance.NetService.Platform, sender.NetId));
        return new HoverTip(new LocString("cards", key + ".title"), description);
    }
}

/// <summary>跟踪「键盘给你」借出的攻击牌副本。接收者打出带升级代行标记的副本时，发送者抽牌。副本留在手中到回合末时，发送者获得格挡。</summary>
public sealed partial class FriendCombat
{
    // 列表仅供回合末逐张清除标签；奖励的等级、出牌者和接收者都从实牌的有效标签读取。
    private readonly List<KeyboardMark> _keyboardMarks = [];

    private KeyboardMark? ConsumeKeyboardMark(CardModel card, Player recipient)
    {
        var mark = KeyboardMark.Find(card);
        if (mark == null || mark.Copy != card || mark.Recipient != recipient) return null;
        _keyboardMarks.Remove(mark);
        mark.End();
        return mark;
    }

    private async Task OnKeyboardPlayed(PlayerChoiceContext ctx, CardModel card, Player player)
    {
        var mark = ConsumeKeyboardMark(card, player);
        if (mark is { Upgraded: true } && mark.Sender.Creature.IsAlive)
            await CardPileCmd.Draw(ctx, KeyboardMark.DrawCount, mark.Sender);
    }

    /// <summary>在接收者清理手牌前消费标签。在其他牌堆的复制品也到期，但不支付留牌奖励。</summary>
    internal async Task SettleKeyboardHand(Player recipient)
    {
        if (_keyboardMarks.Count == 0) return;
        foreach (var entry in _keyboardMarks.Where(k => k.Recipient == recipient).ToArray())
        {
            var mark = ConsumeKeyboardMark(entry.Copy, recipient);
            if (mark != null && mark.Copy.Owner == recipient && mark.Copy.Pile?.Type == PileType.Hand
                && mark.Sender.Creature.IsAlive)
                await Shield(mark.Sender, KeyboardMark.BlockAmount);
        }
    }

    /// <summary>额外回合中部分队友不走手牌清理；在本回合结束时同样判定留手，并清除剩余标签。</summary>
    internal async Task FinishKeyboardTurn()
    {
        if (_keyboardMarks.Count == 0) return;
        foreach (var recipient in _keyboardMarks.Select(k => k.Recipient).Distinct().ToArray())
            await SettleKeyboardHand(recipient);
        foreach (var remaining in _keyboardMarks) remaining.End();
        _keyboardMarks.Clear();
    }

    /// <summary>先登记再入手，让首次展示和生成时触发的出牌也能读到同一份标记。</summary>
    internal async Task GiveKeyboardCopy(Player sender, Player recipient, CardModel copy, bool upgraded)
    {
        var mark = new KeyboardMark(sender, recipient, copy, upgraded);
        _keyboardMarks.Add(mark);
        try
        {
            await CardPileCmd.AddGeneratedCardToCombat(copy, PileType.Hand, sender);
        }
        finally
        {
            // 满手时正常落入弃牌堆；没有进入战斗牌堆的副本不再跟踪。
            if (copy.Pile?.IsCombatPile != true)
            {
                _keyboardMarks.Remove(mark);
                mark.End();
            }
        }
    }
}
