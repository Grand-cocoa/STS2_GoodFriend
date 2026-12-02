namespace GoodFriend;

/// <summary>留着过年？给队友格挡，并挂上用药时兑现的抽牌奖励。</summary>
public sealed class GfSavePotion() : TeammateCard(1, CardType.Skill, CardRarity.Uncommon)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(8, ValueProp.Move), new CardsVar(1)];
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player friend)
    {
        await CreatureCmd.GainBlock(friend.Creature, DynamicVars.Block, play);
        await PowerCmd.Apply<GfSavePotionPower>(ctx, friend.Creature, DynamicVars.Cards.BaseValue, Owner.Creature, this);
    }
    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(3);
}
