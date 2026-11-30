using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.HoverTips;

namespace GoodFriend;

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

public sealed class GfTrustMe() : FriendCard(0, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(6, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower(GfCalloutPower.Create(IsUpgraded))];
    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        Creature target = play.Target!;
        await Strike(ctx, play, target, DynamicVars.Damage.BaseValue);
        // 这一下可以触发目标已有的报点；它结算完毕才施加本张牌的一层。
        if (target.IsAlive) await PowerCmd.Apply(ctx, GfCalloutPower.Create(IsUpgraded), target, 1, Owner.Creature, this);
    }
}

public sealed class GfFocusFire() : FriendCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(5, ValueProp.Move)];
    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
        => DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, play).TargetingAllOpponents(CombatState!)
            .WithHitFx("vfx/vfx_attack_slash").Execute(ctx);

    public override decimal ModifyDamageAdditive(Creature? target, decimal amount, ValueProp props, Creature? dealer,
        CardModel? cardSource, CardPlay? cardPlay)
        => cardSource == this && target != null && CombatState != null && Rules.HitByAnother(Owner, target) ? Level(5, 8) : 0;
}

public sealed class GfSaveShield() : FriendCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(8, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<GfEnergySparkPower>()];
    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        Creature target = play.Target!;
        var strike = await Strike(ctx, play, target, DynamicVars.Damage.BaseValue);
        // 原攻击结算后才施加火花，这一击本身不会领取新火花。
        if (target.IsAlive && strike.Results.SelectMany(r => r).Any(r => r.Receiver == target && r.WasBlockBroken))
            await PowerCmd.Apply<GfEnergySparkPower>(ctx, target, 1, Owner.Creature, this);
    }
    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(4);
}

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
