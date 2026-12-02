using MegaCrit.Sts2.Core.Models.Cards;

namespace GoodFriend;

/// <summary>这题我会：猜测队友接下来抽到的牌型。</summary>
public sealed class GfQuiz() : TeammateCard(0, CardType.Skill, CardRarity.Uncommon)
{
    // 猜中时仅降低第一张抽到的牌在本回合的费用。
    private const int CorrectGuessDiscount = 2;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player friend)
    {
        var combat = CombatState!;
        CardModel? guess = await ChoicePreviewCard.Pick(ctx, Owner,
            [combat.CreateCard<GfGuessAttack>(Owner), combat.CreateCard<GfGuessSkill>(Owner), combat.CreateCard<GfGuessPower>(Owner)]);

        // 未选中选项或没抽到牌都按猜错结算。
        CardModel? drawn = friend.Creature.IsAlive ? await CardPileCmd.Draw(ctx, friend) : null;
        if (drawn != null && guess?.Type == drawn.Type)
        {
            if (!drawn.EnergyCost.CostsX) drawn.EnergyCost.AddThisTurn(-CorrectGuessDiscount);
            if (IsUpgraded) await CardPileCmd.Draw(ctx, friend);
        }
        else
        {
            var dazed = combat.CreateCard<Dazed>(Owner);
            await CardPileCmd.AddGeneratedCardToCombat(dazed, PileType.Draw, Owner, CardPilePosition.Top);
        }
    }
}
