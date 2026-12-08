namespace GoodFriend;

/// <summary>为「收破烂喽」按状态牌实例记录各施加者应得的格挡，回合末汇总结算，并保留标签供下一玩家回合前查看。</summary>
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
