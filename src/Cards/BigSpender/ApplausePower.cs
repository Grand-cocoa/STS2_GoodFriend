using MegaCrit.Sts2.Core.Localization;

namespace GoodFriend;

/// <summary>显示「老板大气」本轮是否还有可触发的抽牌奖励，并在状态移除时清理持有人的奖励记录。</summary>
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
