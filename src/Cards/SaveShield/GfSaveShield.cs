using MegaCrit.Sts2.Core.HoverTips;

namespace GoodFriend;

/// <summary>盾给我留着：击破格挡后，给存活的目标留下火花。</summary>
public sealed class GfSaveShield() : FriendCard(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(8, ValueProp.Move), new IntVar(nameof(ShieldDamage.BlockMultiplier), ShieldDamage.BlockMultiplier)];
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
