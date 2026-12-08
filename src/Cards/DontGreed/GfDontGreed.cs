using MegaCrit.Sts2.Core.HoverTips;

namespace GoodFriend;

/// <summary>别贪刀：给队友格挡和两张《就一下》。</summary>
public sealed class GfDontGreed() : TeammateCard(1, CardType.Skill, CardRarity.Uncommon)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(8, ValueProp.Move)];
    // 升级后的格挡恰好能抵消两张《就一下+》各 6 点的自伤。
    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(4);

    // 悬停时直接展示队友会拿到的普通或升级攻击牌。
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<GfOneTap>(IsUpgraded)];
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player player)
    {
        await CreatureCmd.GainBlock(player.Creature, DynamicVars.Block, play);
        for (int n = 0; n < 2; n++)
        {
            var stab = CombatState!.CreateCard<GfOneTap>(player);
            if (IsUpgraded) CardCmd.Upgrade(stab);
            await CardPileCmd.AddGeneratedCardToCombat(stab, PileType.Hand, Owner);
        }
    }
}
