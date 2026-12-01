namespace GoodFriend;

public sealed partial class FriendCombat
{
    private readonly ScrapClaims<Player, CardModel> _scrap = new();

    /// <summary>直接读取原版全部五个战斗牌堆，包括弃牌堆和消耗堆。</summary>
    private static IEnumerable<GfPot> OwnedPots(Player player) =>
        player.PlayerCombatState?.AllCards.OfType<GfPot>() ?? Enumerable.Empty<GfPot>();

    private async Task PassPots(Player holder, GfPot[] pots)
    {
        foreach (var pot in pots)
        {
            if (!holder.Creature.IsAlive) return;
            if (pot.Owner != holder || pot.Pile?.IsCombatPile != true) continue;
            var recipient = HotPotRules.ChooseRecipient(holder, _combat.Players.Where(p => p.Creature.IsAlive),
                p => p.NetId, holder.RunState.Rng.CombatTargets.NextInt);
            if (recipient == null) return;
            await GivePot(pot, holder, recipient);
        }
    }

    /// <summary>交出原牌实例。原版会处理手牌上限，只有归属真正变更后才增加伤害。</summary>
    private static async Task GivePot(GfPot pot, Player holder, Player recipient)
    {
        await CardPileCmd.GiveToAnotherPlayer(pot, recipient, PileType.Hand);
        if (pot.Owner != recipient) return;
        pot.CountPass();
        PotHandView.Refresh(pot, holder);
    }

    private async Task ExplodePots(PlayerChoiceContext ctx)
    {
        // 先记住归属和伤害。原版永久移除命令会清空 Owner，多口锅的第一次爆炸也可能击倒持有人。
        var pending = _combat.Players.SelectMany(OwnedPots).OrderBy(NetCombatCardDb.Instance.GetCardId)
            .Select(pot => (Card: pot, Holder: pot.Owner.Creature, Damage: pot.DamageAtExplosion)).ToArray();
        foreach (var (card, holder, damage) in pending)
        {
            if (card.Pile?.IsCombatPile != true) continue;
            await CardPileCmd.RemoveFromCombat(card);
            if (holder.IsAlive) await FriendCard.Hit(ctx, holder, damage.Holder);
            foreach (var enemy in _combat.Enemies.Where(c => c.IsAlive).ToArray()) await FriendCard.Hit(ctx, enemy, damage.Enemies);
        }
    }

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
