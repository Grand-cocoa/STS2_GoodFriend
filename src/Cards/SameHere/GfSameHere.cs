using MegaCrit.Sts2.Core.Hooks;

namespace GoodFriend;

/// <summary>俺也一样：为队友建立搭档功效，记录本次配对的格挡数。</summary>
public sealed class GfSameHere() : TeammateCard(1, CardType.Power, CardRarity.Uncommon)
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(5, ValueProp.Move)];
    protected override Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player teammate)
    {
        // 每张牌按出牌者当时的格挡修正计入配对。兑现时直接发放这个整数，不再重复加敏捷。
        var block = DynamicVars.Block;
        int amount = (int)Hook.ModifyBlock(CombatState!, Owner.Creature, block.BaseValue, block.Props, this, null, out _);
        return PowerCmd.Apply<GfEchoPower>(ctx, teammate.Creature, amount, Owner.Creature, this);
    }
    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(1);
}
