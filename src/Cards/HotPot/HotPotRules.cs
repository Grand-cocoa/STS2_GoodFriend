namespace GoodFriend;

/// <summary>统一判定手动出牌、按联机顺序选择接锅队友，并计算升级与转手后的爆炸伤害。</summary>
internal static class HotPotRules
{
    private const int InitialHolderDamage = 5;
    private const int InitialEnemyDamage = 4;
    // 原版用 IsAutoPlay 区分自动出牌，用 PlayIndex 的首段区分手打和后续额外重复。
    internal static bool IsManualPlay(bool isAutoPlay, bool firstInSeries) => !isAutoPlay && firstInSeries;
    internal static int HolderIncrease(bool upgraded) => upgraded ? 1 : 2;
    internal static int EnemyIncrease(bool upgraded) => upgraded ? 3 : 4;

    internal static (int Holder, int Enemies) Damage(int passes, bool upgraded) =>
        (InitialHolderDamage + passes * HolderIncrease(upgraded), InitialEnemyDamage + passes * EnemyIncrease(upgraded));

    /// <summary>各端按玩家网络编号排列候选，只有多人可接时才消耗战斗随机数。</summary>
    internal static TPlayer? ChooseRecipient<TPlayer>(TPlayer holder, IEnumerable<TPlayer> livingPlayers,
        Func<TPlayer, ulong> playerId, Func<int, int> roll) where TPlayer : class
    {
        var holderId = playerId(holder);
        var candidates = livingPlayers.Where(p => playerId(p) != holderId).OrderBy(playerId).ToArray();
        return candidates.Length > 1 ? candidates[roll(candidates.Length)] : candidates.FirstOrDefault();
    }
}
