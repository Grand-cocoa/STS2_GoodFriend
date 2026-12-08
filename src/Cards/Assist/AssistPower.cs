using MegaCrit.Sts2.Core.Entities.Powers;

namespace GoodFriend;

/// <summary>敌人血条下的一份助攻。即使同一玩家重复施加，每份也保留自己的出牌者。</summary>
public sealed class GfAssistPower : FriendPower
{
    // 其他玩家完成击杀时，每份标记各给出牌者和击杀者这两笔赏金。
    internal const int AssistantGold = 10;
    internal const int KillerGold = 5;

    internal override string Illustration => "GF_ASSIST";
    public override PowerType Type => PowerType.None;
    public override PowerStackType StackType => PowerStackType.Single;
    public override PowerInstanceType InstanceType => PowerInstanceType.Instanced;
    protected override IEnumerable<DynamicVar> CanonicalVars => RewardVars();

    /// <summary>牌面及两种视角的状态说明都读取结算所用的金额。</summary>
    internal static IEnumerable<DynamicVar> RewardVars() =>
        [new IntVar(nameof(AssistantGold), AssistantGold), new IntVar(nameof(KillerGold), KillerGold)];
}
