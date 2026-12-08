namespace GoodFriend;

/// <summary>《盾给我留着》每花 1 点攻击伤害最多击破 3 点格挡，余下的攻击伤害照常扣血。</summary>
internal static class ShieldDamage
{
    // 同时用于扣盾计算和中英文卡面。
    internal const int BlockMultiplier = 3;

    internal static decimal AgainstBlock(decimal damage, int block)
    {
        if (damage <= 0 || block <= 0) return damage;

        // 破完整面盾至少花费向上取整的攻击点数，多出的扣盾量不能溢出到生命。
        decimal costToBreak = decimal.Ceiling((decimal)block / BlockMultiplier);
        decimal bonus = Math.Min(damage * (BlockMultiplier - 1), block - costToBreak);
        return damage + bonus;
    }
}
