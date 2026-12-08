namespace GoodFriend;

/// <summary>处理战斗中的锅：从持有者的牌堆移交原牌，并在玩家方回合末结算爆炸。</summary>
public sealed partial class FriendCombat
{
    /// <summary>直接读取原版全部五个战斗牌堆，包括弃牌堆和消耗堆。</summary>
    private static IEnumerable<GfPot> OwnedPots(Player player) =>
        player.PlayerCombatState?.AllCards.OfType<GfPot>() ?? Enumerable.Empty<GfPot>();

    /// <summary>只抓取玩家本次亲自出牌前就有的锅，开锅本身、自动打出和额外重复不多传一次。</summary>
    private static GfPot[] SnapshotPots(CardPlay play) => HotPotRules.IsManualPlay(play.IsAutoPlay, play.IsFirstInSeries)
        ? OwnedPots(play.Player).OrderBy(NetCombatCardDb.Instance.GetCardId).ToArray()
        : [];

    private async Task PassPots(Player holder, GfPot[]? pots)
    {
        if (pots == null) return;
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
}
