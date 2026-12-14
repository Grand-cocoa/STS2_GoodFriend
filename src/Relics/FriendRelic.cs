using MegaCrit.Sts2.Core.Runs;

namespace GoodFriend;

/// <summary>合作遗物统一使用包内的透明图，商店、背包与详情页共用同一张。</summary>
public abstract class FriendRelic : RelicModel
{
    public override string PackedIconPath => $"res://GoodFriend/relics/{Id.Entry}.png";
    protected override string PackedIconOutlinePath => PackedIconPath;
    protected override string BigIconPath => PackedIconPath;
    protected override bool IsAllowedInternal(IRunState runState) => runState.Players.Count > 1;
}
