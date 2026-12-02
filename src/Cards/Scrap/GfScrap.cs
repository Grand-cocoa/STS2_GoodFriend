namespace GoodFriend;

/// <summary>收破烂喽：获得格挡并登记本回合的回收效果。</summary>
public sealed class GfScrap() : FriendCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new BlockVar(5, ValueProp.Move), new IntVar("ReclaimBlock", ScrapClaims<Player, CardModel>.BlockPerCard)];
    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play);
        Rules.MarkScrap(Owner);
    }
    protected override void OnUpgrade() => AddKeyword(CardKeyword.Retain);
}
