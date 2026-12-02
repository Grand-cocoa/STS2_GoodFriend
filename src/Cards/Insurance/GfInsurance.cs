namespace GoodFriend;

/// <summary>意外死亡：给队友投保，死亡后的理赔由战斗逻辑处理。</summary>
public sealed class GfInsurance() : TeammateCard(2, CardType.Skill, CardRarity.Rare)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player teammate)
        => PowerCmd.Apply<GfDeathPolicy>(ctx, teammate.Creature, Level(1, 2), Owner.Creature, this);
}
