using MegaCrit.Sts2.Core.HoverTips;

namespace GoodFriend;

/// <summary>这锅谁背：生成一张与母牌升级状态相同的《锅》。</summary>
public sealed class GfHotPot() : FriendCard(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<GfPot>(IsUpgraded)];
    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        var pot = CombatState!.CreateCard<GfPot>(Owner);
        if (IsUpgraded) CardCmd.Upgrade(pot);
        await CardPileCmd.AddGeneratedCardToCombat(pot, PileType.Hand, Owner);
    }
}
