namespace GoodFriend;

/// <summary>为「说好集火呢」记录本轮用攻击牌命中各敌人的玩家。</summary>
public sealed partial class FriendCombat
{
    private readonly Dictionary<Creature, HashSet<Player>> _hits = [];

    internal bool HitByAnother(Player player, Creature target)
        => _hits.TryGetValue(target, out var hitters) && hitters.Any(p => p != player);

    private void RecordFocusFireHit(Player attacker, Creature target, ValueProp props, CardModel? source)
    {
        if (target.Side == CombatSide.Enemy && source?.Type == CardType.Attack && props.HasFlag(ValueProp.Move))
        {
            if (!_hits.TryGetValue(target, out var hitters)) _hits[target] = hitters = [];
            hitters.Add(attacker);
        }
    }

    private void ClearFocusFireHits() => _hits.Clear();
}
