namespace GoodFriend;

/// <summary>按解锁状态筛选多人牌，供初始牌变化和商店进货共用。</summary>
public static class MultiplayerPool
{
    internal static IEnumerable<CardModel> Unlocked(Player player, IEnumerable<CardPoolModel> pools) =>
        pools.SelectMany(pool => pool.GetUnlockedCards(player.UnlockState, player.RunState.CardMultiplayerConstraint))
            .Where(card => card.MultiplayerConstraint == CardMultiplayerConstraint.MultiplayerOnly && card is not GfCrowd)
            .DistinctBy(card => card.Id)
            .OrderBy(card => card.Id.Entry, StringComparer.Ordinal);
}
