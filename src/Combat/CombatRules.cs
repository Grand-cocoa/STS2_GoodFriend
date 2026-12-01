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

internal sealed class ScrapClaims<TPlayer, TCard> where TPlayer : notnull where TCard : class
{
    // 每次施加为随后因虚无消耗的每张状态牌提供的格挡。
    internal const int BlockPerCard = 3;

    private readonly List<TPlayer> _collectors = [];
    // 每张实体牌只记到上次领取时已经结算的施加次数，同名副本独立领取。
    private readonly Dictionary<TCard, int> _claimedCounts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<TPlayer, int> _payouts = [];
    // 回合末锁定当时各张实牌的标签。敌方回合新生成的牌不会继承上一回合的说明。
    private readonly Dictionary<TCard, KeyValuePair<TPlayer, int>[]> _labelsUntilNextTurn =
        new(ReferenceEqualityComparer.Instance);

    internal bool Active => _collectors.Count > 0;

    internal void Mark(TPlayer owner) => _collectors.Add(owner);

    internal bool HasReward(TCard card) => _claimedCounts.GetValueOrDefault(card) < _collectors.Count;

    internal bool HasLabel(TCard card) => Active || _labelsUntilNextTurn.ContainsKey(card);

    /// <summary>有待领格挡时显示待领金额；已经触发的牌仍保留施加者和格挡数，直到下一玩家回合。</summary>
    internal IEnumerable<KeyValuePair<TPlayer, int>> LabelRewardsFor(TCard card)
    {
        if (!Active) return _labelsUntilNextTurn.GetValueOrDefault(card) ?? [];
        return HasReward(card) ? RewardsFor(card) : RewardsFrom(0);
    }

    /// <summary>按施加者合并该状态牌尚未领取的格挡，牌的类型由调用者筛选。</summary>
    internal IEnumerable<KeyValuePair<TPlayer, int>> RewardsFor(TCard card) =>
        RewardsFrom(_claimedCounts.GetValueOrDefault(card));

    private IEnumerable<KeyValuePair<TPlayer, int>> RewardsFrom(int start) =>
        _collectors.Skip(start)
            .GroupBy(owner => owner)
            .Select(group => new KeyValuePair<TPlayer, int>(group.Key, group.Count() * BlockPerCard));

    internal void Exhaust(TCard card, bool ethereal)
    {
        if (!ethereal || !HasReward(card)) return;
        foreach (var (owner, amount) in RewardsFor(card))
            _payouts[owner] = _payouts.GetValueOrDefault(owner) + amount;
        _claimedCounts[card] = _collectors.Count;
    }

    internal KeyValuePair<TPlayer, int>[] Settle(IEnumerable<TCard> statusCards)
    {
        if (!Active) return [];
        foreach (var card in statusCards) _labelsUntilNextTurn[card] = LabelRewardsFor(card).ToArray();
        var earned = _payouts.ToArray();
        _collectors.Clear();
        _claimedCounts.Clear();
        _payouts.Clear();
        return earned;
    }

    /// <summary>下一玩家回合开始时只移除上回合留下的标签。</summary>
    internal bool ExpireLabels()
    {
        if (_labelsUntilNextTurn.Count == 0) return false;
        _labelsUntilNextTurn.Clear();
        return true;
    }
}
