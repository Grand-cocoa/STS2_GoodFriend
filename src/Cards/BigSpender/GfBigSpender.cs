namespace GoodFriend;

/// <summary>老板大气：登记本场战斗的喝彩效果，监听队友的高费出牌。</summary>
public sealed class GfBigSpender() : FriendCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self)
{
    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        Rules.ApplauseCards.Add(new(Owner, IsUpgraded));
        await PowerCmd.Apply<GfApplausePower>(ctx, Owner.Creature, 1, Owner.Creature, this);
    }
}
