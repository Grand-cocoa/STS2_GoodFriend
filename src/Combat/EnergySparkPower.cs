using MegaCrit.Sts2.Core.Entities.Powers;

namespace GoodFriend;

/// <summary>每次破盾在敌人身上留下一份火花，独立记录不可领取它的施加者。</summary>
public sealed class GfEnergySparkPower : FriendPower
{
    private const int EnergyReward = 1;
    private bool _claimed;
    internal override string Illustration => "GF_SAVE_SHIELD";
    public override PowerType Type => PowerType.None;
    public override PowerStackType StackType => PowerStackType.Single;
    public override PowerInstanceType InstanceType => PowerInstanceType.Instanced;

    internal static async Task OnHit(Creature? dealer, DamageResult result)
    {
        var target = result.Receiver;
        var attacker = dealer?.Player ?? dealer?.PetOwner;
        if (result.UnblockedDamage <= 0 || target.Side != CombatSide.Enemy || attacker == null) return;
        var sparks = target.GetPowerInstances<GfEnergySparkPower>()
            .Where(s => !s._claimed && s.Applier?.Player is { } issuer && issuer != attacker).ToArray();

        // 先锁定本次伤害触发的所有实例，避免移除状态或回能引发嵌套伤害时重复领取。
        foreach (var spark in sparks) spark._claimed = true;
        foreach (var spark in sparks)
        {
            if (target.Powers.Contains(spark)) await PowerCmd.Remove(spark);
            await PlayerCmd.GainEnergy(EnergyReward, attacker);
        }
    }

    /// <summary>只在施加的回合有效。未被领取的火花在本方回合结束后移除。</summary>
    public override Task AfterSideTurnEndLate(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
        => Owner.Powers.Contains(this) ? PowerCmd.Remove(this) : Task.CompletedTask;
}
