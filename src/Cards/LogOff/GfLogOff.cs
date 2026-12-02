namespace GoodFriend;

/// <summary>我先下了：消耗剩余能量支援队友，随后结束自己的回合。</summary>
public sealed class GfLogOff() : TeammateCard(0, CardType.Skill, CardRarity.Rare)
{
    // 与《华丽收场》一样，只在原版检查卡牌是否可打出时判断门槛，此时尚未支付 X 费。
    private const int MinimumEnergy = 1;
    protected override bool IsPlayable => Owner.PlayerCombatState?.Energy >= MinimumEnergy;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new IntVar(nameof(MinimumEnergy), MinimumEnergy)];
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override bool HasEnergyCostX => true;
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player recipient)
    {
        await PlayerCmd.GainEnergy(ResolveEnergyXValue() + 1, recipient);
        await CardPileCmd.Draw(ctx, Level(1, 2), recipient);
        PlayerCmd.EndTurn(Owner, canBackOut: false);
    }
}
