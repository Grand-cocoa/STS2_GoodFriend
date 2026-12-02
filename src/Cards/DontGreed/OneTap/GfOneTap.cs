namespace GoodFriend;

/// <summary>就一下：由《别贪刀》生成，出牌时先承受自伤，再攻击敌人。</summary>
public sealed class GfOneTap() : TransientCard(0, CardType.Attack, TargetType.AnyEnemy)
{
    // 两版共用这笔自伤，牌面和结算都从同一个变量取值。
    private const string SelfDamage = "SelfDamage";
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Ethereal, CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new IntVar(SelfDamage, 4), new DamageVar(6, ValueProp.Move)];
    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        // 先让格挡抵消自伤，余量由生命承受，随后按普通攻击结算对敌伤害。
        await CreatureCmd.Damage(ctx, Owner.Creature, DynamicVars[SelfDamage].BaseValue,
            ValueProp.Move | ValueProp.Unpowered, this, play);
        await Strike(ctx, play, play.Target!, DynamicVars.Damage.BaseValue);
    }
    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2);
}
