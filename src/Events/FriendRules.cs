namespace GoodFriend;

/// <summary>只有选择人数决定的结果在这里计算，与客户端提交顺序和界面无关。</summary>
internal static class FriendRules
{
    internal const int PhotoThreshold = 3;
    internal const int CapThreshold = 3;
    internal const int ShopDiscount = 25;
    internal const int LostGold = 35;
    internal const int SelfieHeal = 5;

    // 有人抢锅就喝不到汤。洗碗工钱按菜单选择计算，即使抢锅也不会改变工资。
    internal static SoupReward Meal(SoupChoice choice, int drinkers, int takers) => choice switch
    {
        SoupChoice.Drink when takers == 0 => new(Health: drinkers == 1 ? 12 : 3),
        SoupChoice.Wash => new(Gold: drinkers == 0 ? 30 : 15),
        SoupChoice.Take when takers == 1 => new(GetsPot: true),
        SoupChoice.Take => new(Health: -6),
        _ => default
    };

    internal static int DiscountedPrice(int price) => Math.Max(0, price - ShopDiscount);
}

/// <summary>未提交与掉线跳过分开记录，掉线玩家不会计入喝汤或争锅人数。</summary>
internal enum SoupChoice { Pending, Drink, Wash, Take, Skipped }
internal readonly record struct SoupReward(int Health = 0, int Gold = 0, bool GetsPot = false);
