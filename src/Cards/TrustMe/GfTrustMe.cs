using MegaCrit.Sts2.Core.HoverTips;

namespace GoodFriend;

/// <summary>他大残，信我：伤害结算后为存活的目标添加报点。</summary>
public sealed class GfTrustMe() : FriendCard(0, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new DamageVar(6, ValueProp.Move)];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower(GfCalloutPower.Create(IsUpgraded))];
    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        Creature target = play.Target!;
        await Strike(ctx, play, target, DynamicVars.Damage.BaseValue);
        // 这一下可以触发目标已有的报点；它结算完毕才施加本张牌的一层。
        if (target.IsAlive) await PowerCmd.Apply(ctx, GfCalloutPower.Create(IsUpgraded), target, 1, Owner.Creature, this);
    }
}
