namespace GoodFriend;

/// <summary>为「老板大气」保存每份能力的出牌者和触发轮次，在队友打出高费牌后结算奖励。</summary>
public sealed partial class FriendCombat
{
    /// <summary>记录一份「老板大气」的持有人、升级情况与最近触发轮次，使同一人打出的多份能力各自结算。</summary>
    internal sealed record Applause(Player Owner, bool Upgraded)
    {
        internal int LastRound = -1;
    }
    internal readonly List<Applause> ApplauseCards = [];
    // 读取现有战斗记录，悬停和绘制角标不会创建战斗监听器。
    internal static IEnumerable<Applause> ApplauseFor(ICombatState state, Player? owner) =>
        Battles.TryGetValue(state, out var battle) ? battle.ApplauseCards.Where(a => a.Owner == owner) : [];

    private async Task SettleApplause(PlayerChoiceContext ctx, CardPlay play, Player player)
    {
        if (play.IsFirstInSeries && play.Resources.EnergySpent >= 2)
        {
            foreach (var perk in ApplauseCards.Where(a => a.Owner != player && a.Owner.Creature.IsAlive
                         && a.LastRound != _combat.RoundNumber).ToArray())
            {
                perk.LastRound = _combat.RoundNumber;
                perk.Owner.Creature.GetPower<GfApplausePower>()?.RefreshIndicator();
                await CardPileCmd.Draw(ctx, perk.Owner);
                if (perk.Upgraded) await Shield(player, GfApplausePower.BonusBlock);
            }
        }
    }
}
