namespace GoodFriend;

/// <summary>将「收破烂喽」接入战斗牌堆：临时赋予状态牌虚无，记录因虚无消耗的牌，并在玩家方回合末向施加者发放格挡。</summary>
public sealed partial class FriendCombat
{
    private readonly ScrapClaims<Player, CardModel> _scrap = new();

    internal void MarkScrap(Player collector)
    {
        _scrap.Mark(collector);
        RefreshScrapCards();
    }

    // 和原版战斗内动态赋予关键词的能力一样，实牌入堆即可获得虚无，回合结束后恢复自身的关键词。
    internal bool AddScrapKeyword(CardModel card, ISet<CardKeyword> keywords) =>
        _scrap.Active && card.Type == CardType.Status && card.Pile?.IsCombatPile == true
            && keywords.Add(CardKeyword.Ethereal);

    /// <summary>提示从实牌所在的战斗读取。永久牌组和图鉴里的同名牌不会获得回收。</summary>
    internal static ScrapClaims<Player, CardModel>? ScrapFor(CardModel card) =>
        card.Pile?.IsCombatPile == true && card.Owner.Creature.CombatState is { } state
            && Battles.TryGetValue(state, out var battle) ? battle._scrap : null;

    private IEnumerable<CardModel> CombatStatusCards() => _combat.Players
        .SelectMany(player => player.PlayerCombatState?.AllCards ?? Enumerable.Empty<CardModel>())
        .Where(card => card.Type == CardType.Status);

    private void RefreshScrapCards()
    {
        foreach (var card in CombatStatusCards().ToArray())
        {
            card.InvokeKeywordsChanged();
            KeyboardCardView.RefreshHand(card);
        }
    }

    public Task AfterCardExhausted(PlayerChoiceContext ctx, CardModel card, bool causedByEthereal)
    {
        if (card.Type == CardType.Status) _scrap.Exhaust(card, causedByEthereal);
        return Task.CompletedTask;
    }

    public async Task AfterSideTurnEndLate(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player) return;
        await FinishKeyboardTurn();
        if (!_scrap.Active) return;
        var payouts = _scrap.Settle(CombatStatusCards());
        RefreshScrapCards();
        foreach (var (collector, amount) in payouts)
            if (collector.Creature.IsAlive) await Shield(collector, amount);
    }
}
