namespace GoodFriend;

/// <summary>为「俺也一样」记录搭档双方每回合各自打出的首张牌，双方都出牌后仅比较一次牌型。</summary>
internal struct EchoTurn<TCardType> where TCardType : struct, Enum
{
    private TCardType? _issuerOpening;
    private TCardType? _partnerOpening;
    private bool _listening;

    internal void Begin()
    {
        _issuerOpening = _partnerOpening = null;
        _listening = true;
    }

    /// <summary>只记双方各自的首张牌；两人的首牌都确定时，本回合只判定一次。</summary>
    internal bool RecordFirst(bool isIssuer, TCardType type)
    {
        if (!_listening) return false;
        if (isIssuer) _issuerOpening ??= type;
        else _partnerOpening ??= type;
        if (!_issuerOpening.HasValue || !_partnerOpening.HasValue) return false;
        _listening = false;
        return EqualityComparer<TCardType>.Default.Equals(_issuerOpening.Value, _partnerOpening.Value);
    }
}
