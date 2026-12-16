namespace GoodFriend;

/// <summary>根据选择人数和交出的物品决定结果，与客户端提交顺序和界面无关。</summary>
internal static class FriendRules
{
    internal const int PhotoThreshold = 3;
    internal const int CapThreshold = 3;
    internal const int ShopDiscount = 25;
    internal const int LostGold = 35;
    internal const int SelfieHeal = 5;

    // 端锅前必须能承受完整的争抢伤害，独自端锅也使用同一门槛。
    internal const int PotContestDamage = 6;
    internal static bool CanTakePot(int currentHp) => currentHp > PotContestDamage;

    // 有人抢锅就喝不到汤。洗碗工钱按菜单选择计算，即使抢锅也不会改变工资。
    internal static SoupReward Meal(SoupChoice choice, int drinkers, int takers) => choice switch
    {
        SoupChoice.Drink when takers == 0 => new(Health: drinkers == 1 ? 12 : 3),
        SoupChoice.Wash => new(Gold: drinkers == 0 ? 30 : 15),
        SoupChoice.Take when takers == 1 => new(GetsPot: true),
        SoupChoice.Take => new(Health: -PotContestDamage),
        _ => default
    };

    internal static int DiscountedPrice(int price) => Math.Max(0, price - ShopDiscount);

    // 只数认领同一件失物的人。藏宝图没有可供分发的副本，其他牌沿用原来的复制规则。
    internal static LostItemAction ResolveLostItem(bool isSpoilsMap, int claimants) => claimants switch
    {
        0 => LostItemAction.Return,
        1 => LostItemAction.Transfer,
        _ when isSpoilsMap => LostItemAction.Destroy,
        _ => LostItemAction.Copy
    };
}

/// <summary>单件失物的去向，依次为退回原主、转交、分发复制品、销毁原件。</summary>
internal enum LostItemAction { Return, Transfer, Copy, Destroy }

/// <summary>未提交与掉线跳过分开记录，掉线玩家不会计入喝汤或争锅人数。</summary>
internal enum SoupChoice { Pending, Drink, Wash, Take, Skipped }
internal readonly record struct SoupReward(int Health = 0, int Gold = 0, bool GetsPot = false);
