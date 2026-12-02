namespace GoodFriend;

/// <summary>由玩法显式创建的临时牌，不加入常规牌池，也不会被随机效果生成。</summary>
public abstract class TransientCard(int cost, CardType type, TargetType target, CardRarity rarity = CardRarity.Token)
    : FriendCard(cost, type, rarity, target, false)
{
    public override bool CanBeGeneratedInCombat => false;
    public override bool CanBeGeneratedByModifiers => false;
}
