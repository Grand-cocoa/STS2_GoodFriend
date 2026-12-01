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
    // 每次保单复活额外获得的能量，等玩家的基础能量重置后发放。
    private const int RevivalBonusEnergy = 1;
    private readonly Dictionary<Player, int> _pendingRevivalEnergy = [];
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
        // 状态按原版死亡规则处理，待理赔记录由战斗保存到下个玩家回合。
        foreach (var p in _combat.Players)
        {
            if (_pendingClaims.Redeem(p))
            {
                if (p.Creature.IsAlive) continue;
                // 幻象等效果可能保住保单本身。理赔时只结清本保单一次。
                if (p.Creature.GetPower<GfDeathPolicy>() is { } redeemedPolicy)
                    await PowerCmd.Remove(redeemedPolicy);
                await CreatureCmd.SetCurrentHp(p.Creature, 1);
                p.ActivateHooks();
                _pendingRevivalEnergy[p] = _pendingRevivalEnergy.GetValueOrDefault(p) + RevivalBonusEnergy;
                continue;
            }
            if (!p.Creature.IsAlive) continue;
            if (p.Creature.GetPower<GfDeathPolicy>() is { } policy)
                await PowerCmd.ModifyAmount(ctx, policy, -1, null, null);
            if (p.Creature.GetPower<GfWorkPolicy>() is { Amount: 1 } worker)
                await PowerCmd.Remove(worker);
        }
    }

    public async Task AfterEnergyReset(Player player)
    {
        if (_pendingRevivalEnergy.Remove(player, out int amount))
            await PlayerCmd.GainEnergy(amount, player);
    }
}
