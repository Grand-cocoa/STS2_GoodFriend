namespace GoodFriend;

/// <summary>「工伤报销」在队友身上留下的凭证，供战斗在其受到敌方未被格挡的招式伤害并存活时查找投保人。</summary>
public sealed class GfWorkPolicy : FriendPower
{
    internal override string Illustration => "GF_WORK_COVER";
}

/// <summary>处理「工伤报销」的受伤治疗、投保人抽牌和保单到期，每名队友每场战斗最多领取一次。</summary>
public sealed partial class FriendCombat
{
    internal readonly HashSet<Player> PaidWorkers = [];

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

    private static async Task ExpireWorkPolicy(Player player)
    {
        if (player.Creature.GetPower<GfWorkPolicy>() is { Amount: 1 } worker)
            await PowerCmd.Remove(worker);
    }
}
