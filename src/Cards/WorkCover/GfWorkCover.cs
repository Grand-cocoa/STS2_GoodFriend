namespace GoodFriend;

/// <summary>工伤报销：出牌者承受伤害，为符合条件的队友投保。</summary>
public sealed class GfWorkCover() : TeammateCard(1, CardType.Skill, CardRarity.Uncommon)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player insured)
    {
        await Hit(ctx, Owner.Creature, 1, true);
        if (insured.Creature.IsAlive && !Rules.PaidWorkers.Contains(insured) && !insured.Creature.HasPower<GfWorkPolicy>())
            await PowerCmd.Apply<GfWorkPolicy>(ctx, insured.Creature, IsUpgraded ? 2 : 1, Owner.Creature, this);
    }
}
