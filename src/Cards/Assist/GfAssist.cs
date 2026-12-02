namespace GoodFriend;

/// <summary>我就蹭个助攻：对存活的攻击目标施加助攻标记。</summary>
public sealed class GfAssist() : FriendCard(0, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(1, ValueProp.Move), .. GfAssistPower.RewardVars()];
    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        Creature target = play.Target!;
        await Strike(ctx, play, target, DynamicVars.Damage.BaseValue);
        // 先结算这一下伤害，存活的目标才会获得本张牌的标记。
        if (target.IsAlive) await PowerCmd.Apply<GfAssistPower>(ctx, target, 1, Owner.Creature, this);
    }
    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
}
