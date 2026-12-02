namespace GoodFriend;

/// <summary>留个人关灯：在玩家方回合末根据有剩余能量的人数结算。</summary>
public sealed class GfLightsOut() : FriendCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self)
{
    // 单人和多人留费的基础格挡分别计算，只有前者随卡牌升级。
    internal const int SoloBlock = 8;
    internal const int GroupBlock = 4;
    internal const int VulnerableAmount = 1;
    internal const string SharedBlock = "SharedBlock";
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new BlockVar(SoloBlock, ValueProp.Move), new BlockVar(SharedBlock, GroupBlock, ValueProp.Move),
            new IntVar(nameof(VulnerableAmount), VulnerableAmount)];
    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play) => GfLightsOutPower.Apply(ctx, play);
    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(2);
}
