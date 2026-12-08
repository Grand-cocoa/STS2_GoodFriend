using MegaCrit.Sts2.Core.Entities.Powers;

namespace GoodFriend;

/// <summary>模组功效的共用基类，提供默认增益类型与计数叠层方式，并由各功效指定自己的图标标识。</summary>
public abstract class FriendPower : PowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    internal abstract string Illustration { get; }
}
