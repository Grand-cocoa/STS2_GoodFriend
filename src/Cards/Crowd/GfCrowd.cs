namespace GoodFriend;

/// <summary>好多人啊：多人新局的初始牌，抽到时变为另一张多人牌。</summary>
public sealed class GfCrowd() : FriendCard(0, CardType.Skill, CardRarity.Basic, TargetType.Self)
{
    public override bool CanBeGeneratedInCombat => false;
    public override bool CanBeGeneratedByModifiers => false;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Innate];

    public override async Task AfterCardDrawn(PlayerChoiceContext ctx, CardModel card, bool fromHandDraw)
    {
        if (card != this) return;
        await CardPileCmd.Draw(ctx, Owner);
        if (!IsInCombat || CombatState is not { } combat) return;

        var options = MultiplayerPool.Unlocked(Owner, [Owner.Character.CardPool, Pool])
            .Where(candidate => candidate.CanBeGeneratedInCombat && candidate.IsAllowedInRun(Owner.RunState));
        var chosen = Owner.RunState.Rng.CombatCardGeneration.NextItem(options);
        if (chosen == null) return;

        var replacement = combat.CreateCard(chosen, Owner);
        if (IsUpgraded) CardCmd.Upgrade(replacement);
        CardCmd.ApplyKeyword(replacement, CardKeyword.Retain);
        await CardCmd.Transform(this, replacement);
    }
}
