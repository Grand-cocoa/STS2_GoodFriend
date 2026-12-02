namespace GoodFriend;

/// <summary>指定队友的卡牌，在执行效果前复核目标。</summary>
public abstract class TeammateCard(int cost, CardType type, CardRarity rarity)
    : FriendCard(cost, type, rarity, TargetType.AnyAlly)
{
    internal Player? GetTeammate(Creature? target)
    {
        if (target is not { IsAlive: true, Player: { } teammate, CombatState: { } battle }
            || teammate.NetId == Owner.NetId || battle != Owner.Creature.CombatState) return null;
        return CanTargetTeammate(teammate) ? teammate : null;
    }

    protected virtual bool CanTargetTeammate(Player teammate) => true;

    // 结算前重新确认目标，兼顾自动出牌和选定后已经倒下的队友。
    protected sealed override Task OnPlay(PlayerChoiceContext ctx, CardPlay play) =>
        GetTeammate(play.Target) is { } teammate ? PlayForTeammate(ctx, play, teammate) : Task.CompletedTask;

    protected abstract Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player teammate);
}
