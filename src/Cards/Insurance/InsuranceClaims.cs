namespace GoodFriend;

/// <summary>为「意外死亡」保存已确认死亡的被保人，供团灭判定和下一玩家回合理赔使用；记录独立于死亡时会移除的保单状态。</summary>
internal sealed class InsuranceClaims<TPlayer> where TPlayer : notnull
{
    private readonly HashSet<TPlayer> _pending = [];
    internal bool File(TPlayer player, bool insured, bool prevented) => insured && !prevented && _pending.Add(player);
    internal bool Contains(TPlayer player) => _pending.Contains(player);
    internal bool Redeem(TPlayer player) => _pending.Remove(player);
    internal bool CoversWipe(IEnumerable<TPlayer> party, Func<TPlayer, bool> dead) => _pending.Count > 0 && party.All(dead);
}
