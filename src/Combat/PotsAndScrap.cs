namespace GoodFriend;

public sealed partial class FriendCombat
{
    private readonly ScrapClaims<Player, CardModel> _scrap = new();
    private readonly HashSet<CardModel> _temporaryEthereal = [];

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
        var cards = _combat.Players.SelectMany(p => p.PlayerCombatState!.Hand.Cards)
            .Where(c => c.Type == CardType.Status).ToHashSet();
        _scrap.Mark(collector, cards);
        foreach (var c in cards)
        {
            if (c.Keywords.Contains(CardKeyword.Ethereal)) continue;
            _temporaryEthereal.Add(c);
            CardCmd.ApplyKeyword(c, CardKeyword.Ethereal);
        }
    }

    public Task AfterCardExhausted(PlayerChoiceContext ctx, CardModel card, bool causedByEthereal)
    {
        _scrap.Exhaust(card, causedByEthereal);
        return Task.CompletedTask;
    }

    public async Task AfterSideTurnEndLate(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player) return;
        await FinishKeyboardTurn();
        foreach (var (collector, amount) in _scrap.Settle())
            if (collector.Creature.IsAlive) await Shield(collector, amount);
        foreach (var c in _temporaryEthereal) CardCmd.RemoveKeyword(c, CardKeyword.Ethereal);
        _temporaryEthereal.Clear();
    }
}
