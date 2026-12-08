namespace GoodFriend;

/// <summary>说好集火呢？对队友已经击中过的目标追加伤害。</summary>
public sealed class GfFocusFire() : FriendCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies)
{
    // 命中队友攻击过的敌人时，卡面和攻击使用同一个额外伤害数值。
    private const string FocusBonus = "FocusBonus";
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new DamageVar(5, ValueProp.Move), new IntVar(FocusBonus, 8)];
    protected override void OnUpgrade() => DynamicVars[FocusBonus].UpgradeValueBy(2);

    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, play).TargetingAllOpponents(CombatState!)
            .WithHitFx("vfx/vfx_attack_slash").Execute(ctx);

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? cardSource, CardPlay? cardPlay)
        => cardSource == this && target != null && CombatState != null && Rules.HitByAnother(Owner, target) ? DynamicVars[FocusBonus].BaseValue : 0;
}
