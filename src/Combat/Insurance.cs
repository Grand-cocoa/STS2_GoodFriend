using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Localization;

namespace GoodFriend;

public abstract class FriendPower : PowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    internal abstract string Illustration { get; }
}
public sealed class GfDeathPolicy : FriendPower
{
    internal override string Illustration => "GF_INSURANCE";
}
public sealed class GfWorkPolicy : FriendPower
{
    internal override string Illustration => "GF_WORK_COVER";
}
public sealed class GfApplausePower : FriendPower
{
    // 每份升级能力给触发它的队友提供的固定格挡。
    internal const int BonusBlock = 4;
    internal override string Illustration => "GF_BIG_SPENDER";

    // 角标只表示本轮是否还有可触发的能力，实际叠层和每份奖励仍按原规则保存。
    public override int DisplayAmount
    {
        get
        {
            if (!IsMutable || Owner?.CombatState is not { } state) return 1;
            return FriendCombat.ApplauseFor(state, Owner.Player).Any(a => a.LastRound != state.RoundNumber) ? 1 : 0;
        }
    }

    public override LocString Description
    {
        get
        {
            var text = base.Description;
            bool upgraded = IsMutable && Owner?.CombatState is { } state
                && FriendCombat.ApplauseFor(state, Owner.Player).Any(a => a.Upgraded);
            text.Add(nameof(BonusBlock), upgraded ? BonusBlock : 0);
            return text;
        }
    }

    internal void RefreshIndicator() => InvokeDisplayAmountChanged();

    public override Task BeforeSideTurnStart(PlayerChoiceContext ctx, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState state)
    {
        if (side == CombatSide.Player) RefreshIndicator();
        return Task.CompletedTask;
    }

    public override Task AfterRemoved(Creature oldOwner)
    {
        if (oldOwner.CombatState is { } state) FriendCombat.For(state).ApplauseCards.RemoveAll(p => p.Owner == oldOwner.Player);
        return Task.CompletedTask;
    }
}

public sealed partial class FriendCombat
{
    private readonly InsuranceClaims<Player> _pendingClaims = new();
    internal bool HasClaim(Player player) => _pendingClaims.Contains(player);
    internal bool RescuingWipe => _pendingClaims.CoversWipe(_combat.Players, p => p.Creature.IsDead);

    public async Task AfterDamageReceived(PlayerChoiceContext ctx, Creature target, DamageResult result, ValueProp props,
        Creature? dealer, CardModel? source)
    {
        if (target.Player is not { } player || !target.IsAlive || dealer?.Side != CombatSide.Enemy
            || !props.HasFlag(ValueProp.Move) || result.UnblockedDamage <= 0) return;
        if (target.GetPower<GfWorkPolicy>() is not { } cover || !PaidWorkers.Add(player)) return;
        var issuer = cover.Applier?.Player;
        await PowerCmd.Remove(cover);
        await CreatureCmd.Heal(target, 5);
        if (issuer != null) NextDraw(issuer, 1);
    }

    public async Task AfterDeath(Creature creature, bool wasRemovalPrevented)
    {
        if (creature.Side == CombatSide.Enemy)
            await SettleAssist(creature, wasRemovalPrevented);
        else if (creature.Player is { } player && _pendingClaims.File(player, creature.HasPower<GfDeathPolicy>(), wasRemovalPrevented))
            await PlayerCmd.SetEnergy(0, player);
    }

    private async Task ResolveInsurance(PlayerChoiceContext ctx)
    {
        // The pending claim survives removal of powers by the normal death procedure.
        foreach (var p in _combat.Players)
        {
            if (_pendingClaims.Redeem(p))
            {
                if (p.Creature.IsAlive) continue;
                await CreatureCmd.SetCurrentHp(p.Creature, 1);
                foreach (var buff in p.Creature.Powers.Where(x => x.Type == PowerType.Buff).ToArray())
                    await PowerCmd.Remove(buff);
                p.ActivateHooks();
                NextEnergy(p, 1);
                continue;
            }
            if (!p.Creature.IsAlive) continue;
            if (p.Creature.GetPower<GfDeathPolicy>() is { } policy)
                await PowerCmd.ModifyAmount(ctx, policy, -1, null, null);
            if (p.Creature.GetPower<GfWorkPolicy>() is { Amount: 1 } worker)
                await PowerCmd.Remove(worker);
        }
    }
}
