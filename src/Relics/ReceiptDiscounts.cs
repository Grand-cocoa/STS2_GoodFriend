namespace GoodFriend;

/// <summary>一间店内每位持票者只发放一次优惠。队友各自使用，离店时整个记录随商店丢弃。</summary>
internal sealed class ReceiptDiscounts
{
    private readonly HashSet<ulong> _issuers = [];
    private readonly Dictionary<ulong, int> _spent = [];

    // 每位发过优惠的队友贡献一次，排除买家自己的小票。
    internal int Remaining(ulong buyer)
    {
        int received = _issuers.Count - (_issuers.Contains(buyer) ? 1 : 0);
        return Math.Max(0, received - _spent.GetValueOrDefault(buyer));
    }

    /// <summary>同一笔交易可以同时用掉别人的优惠，并首次触发自己的小票。</summary>
    internal void Complete(ulong buyer, bool success, bool usedDiscount, bool hasReceipt)
    {
        if (!success) return;
        // 不同队友的消息可能交错。先收到的核销也要记住，不能等本机看到发券才扣。
        if (usedDiscount) _spent[buyer] = _spent.GetValueOrDefault(buyer) + 1;
        if (hasReceipt) _issuers.Add(buyer);
    }
}
