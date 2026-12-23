using System.Security.Cryptography;
using System.Text;

namespace GoodFriend;

/// <summary>沿用事件存档的低两位，保留合影和老旧同时生效的情况。</summary>
[Flags]
internal enum EventMark
{
    None = 0,
    Recorded = 1,
    Duplicate = 2
}

/// <summary>老旧的固定加费和纸面样式。仅在生成复制品时抽取，之后直接读取存档位。</summary>
internal static class AgedCardRules
{
    private const int Surcharge = 1;
    private const int TextureShift = 2; // 基本老旧、斜向折痕、纵向折痕、油墨磨损
    private const int DefectShift = 4;  // 无瑕疵、缺墨、套印偏移、条纹
    private const int VariantMask = 0b11;

    /// <summary>每层每个座次最多认领一张。用各端相同的信息取两个独立的样式编号，不推进任何玩法的随机序列。</summary>
    internal static EventMark Mark(EventMark current, ulong seed, int floor, int slot, string cardId)
    {
        if ((current & EventMark.Duplicate) != 0) return current;
        var key = FormattableString.Invariant($"GF_LOST_PROPERTY/{seed}/{floor}/{slot}/{cardId}");
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        int texture = hash[0] & VariantMask;
        int defect = hash[1] & VariantMask;
        return current | EventMark.Duplicate | (EventMark)(texture << TextureShift | defect << DefectShift);
    }

    /// <summary>旧存档仅有复制品标记，样式位全零，正好对应基本老旧和无瑕疵。</summary>
    internal static bool TryGetWear(EventMark marks, out int texture, out int defect)
    {
        texture = ((int)marks >> TextureShift) & VariantMask;
        defect = ((int)marks >> DefectShift) & VariantMask;
        return (marks & EventMark.Duplicate) != 0;
    }

    // X 费和无固定费用沿用原版。余烬指定的零费优先于老旧，普通零费牌仍需加费。
    internal static int BaseCost(int cost, bool costsX, bool hasEmber)
    {
        if (costsX || cost < 0) return cost;
        return hasEmber ? 0 : cost + Surcharge;
    }
}
