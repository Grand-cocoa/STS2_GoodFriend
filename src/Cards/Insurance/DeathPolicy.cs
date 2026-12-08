namespace GoodFriend;

/// <summary>「意外死亡」在被保队友身上显示的保单，层数记录剩余保障回合，死亡时由战斗登记理赔。</summary>
public sealed class GfDeathPolicy : FriendPower
{
    internal override string Illustration => "GF_INSURANCE";
}

/// <summary>在「意外死亡」生效时保存死亡理赔，跨回合复活并在基础能量重置后发放额外能量。</summary>
public sealed partial class FriendCombat
{
    // 每次保单复活额外获得的能量，等玩家的基础能量重置后发放。
    private const int RevivalBonusEnergy = 1;
    private readonly Dictionary<Player, int> _pendingRevivalEnergy = [];
    private readonly InsuranceClaims<Player> _pendingClaims = new();
    internal bool HasClaim(Player player) => _pendingClaims.Contains(player);
    internal bool RescuingWipe => _pendingClaims.CoversWipe(_combat.Players, p => p.Creature.IsDead);

    /// <summary>倒下时登记待理赔保单，复活当回合的基础能量由原版重置。</summary>
    private async Task FileDeathClaim(Creature creature, bool wasRemovalPrevented)
    {
        if (creature.Player is { } player && _pendingClaims.File(player, creature.HasPower<GfDeathPolicy>(), wasRemovalPrevented))
            await PlayerCmd.SetEnergy(0, player);
    }

    /// <summary>返回是否已领取理赔。已由其他效果救起的队友同样结清记录，跳过本轮保单扣减。</summary>
    private async Task<bool> RedeemDeathPolicy(Player player)
    {
        if (!_pendingClaims.Redeem(player)) return false;
        if (player.Creature.IsAlive) return true;
        // 幻象等效果可能保住保单本身。理赔时只结清本保单一次。
        if (player.Creature.GetPower<GfDeathPolicy>() is { } redeemedPolicy)
            await PowerCmd.Remove(redeemedPolicy);
        await CreatureCmd.SetCurrentHp(player.Creature, 1);
        player.ActivateHooks();
        _pendingRevivalEnergy[player] = _pendingRevivalEnergy.GetValueOrDefault(player) + RevivalBonusEnergy;
        return true;
    }

    private static async Task ExpireDeathPolicy(PlayerChoiceContext ctx, Player player)
    {
        if (player.Creature.GetPower<GfDeathPolicy>() is { } policy)
            await PowerCmd.ModifyAmount(ctx, policy, -1, null, null);
    }

    public async Task AfterEnergyReset(Player player)
    {
        if (_pendingRevivalEnergy.Remove(player, out int amount))
            await PlayerCmd.GainEnergy(amount, player);
    }
}
