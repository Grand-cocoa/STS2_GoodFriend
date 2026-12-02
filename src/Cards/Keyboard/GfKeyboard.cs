using MegaCrit.Sts2.Core.HoverTips;

namespace GoodFriend;

/// <summary>键盘给你：把所选攻击牌的临时副本交给队友代打。</summary>
public sealed class GfKeyboard() : TeammateCard(1, CardType.Skill, CardRarity.Rare)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [KeyboardMark.Hover(IsUpgraded)];
    protected override bool IsPlayable => Owner.PlayerCombatState?.Hand.Cards.Any(c => c.Type == CardType.Attack) == true;
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player recipient)
    {
        var chosen = await CardSelectCmd.FromHandForDiscard(ctx, Owner,
            new CardSelectorPrefs(CardSelectorPrefs.DiscardSelectionPrompt, 1), c => c.Type == CardType.Attack, this);
        if (chosen.FirstOrDefault() is not { } original) return;
        await CardCmd.Discard(ctx, original);
        var copy = original.CreateCloneForPlayer(recipient);
        CardCmd.ApplyKeyword(copy, CardKeyword.Ethereal, CardKeyword.Exhaust);
        copy.SetToFreeThisTurn();
        await Rules.GiveKeyboardCopy(Owner, recipient, copy, IsUpgraded);
    }
}
