namespace GoodFriend;

/// <summary>锅的伤害只取决于这张牌的升级状态和成功转手次数。</summary>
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

internal struct EchoTurn<TCardType> where TCardType : struct, Enum
{
    private TCardType? _issuerOpening;
    private TCardType? _partnerOpening;
    private bool _listening;

    internal void Begin()
    {
        _issuerOpening = _partnerOpening = null;
        _listening = true;
    }

    /// <summary>只记双方各自的首张牌；两人的首牌都确定时，本回合只判定一次。</summary>
    internal bool RecordFirst(bool isIssuer, TCardType type)
    {
        if (!_listening) return false;
        if (isIssuer) _issuerOpening ??= type;
        else _partnerOpening ??= type;
        if (!_issuerOpening.HasValue || !_partnerOpening.HasValue) return false;
        _listening = false;
        return EqualityComparer<TCardType>.Default.Equals(_issuerOpening.Value, _partnerOpening.Value);
    }
}

// Powers are removed on death. A filed claim belongs to the battle until the next player turn.
internal sealed class InsuranceClaims<TPlayer> where TPlayer : notnull
{
    private readonly HashSet<TPlayer> _pending = [];
    internal bool File(TPlayer player, bool insured, bool prevented) => insured && !prevented && _pending.Add(player);
    internal bool Contains(TPlayer player) => _pending.Contains(player);
    internal bool Redeem(TPlayer player) => _pending.Remove(player);
    internal bool CoversWipe(IEnumerable<TPlayer> party, Func<TPlayer, bool> dead) => _pending.Count > 0 && party.All(dead);
}

internal sealed class ScrapClaims<TPlayer, TCard> where TPlayer : notnull where TCard : notnull
{
    private readonly List<(TPlayer Owner, HashSet<TCard> Cards)> _claims = [];
    private readonly Dictionary<TPlayer, int> _payouts = [];

    internal void Mark(TPlayer owner, HashSet<TCard> cards) => _claims.Add((owner, cards));

    internal void Exhaust(TCard card, bool ethereal)
    {
        if (!ethereal) return;
        foreach (var (owner, cards) in _claims)
            if (cards.Remove(card)) _payouts[owner] = _payouts.GetValueOrDefault(owner) + 3;
    }

    internal KeyValuePair<TPlayer, int>[] Settle()
    {
        var earned = _payouts.ToArray();
        _claims.Clear();
        _payouts.Clear();
        return earned;
    }
}
