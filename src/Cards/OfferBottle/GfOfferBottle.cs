using MegaCrit.Sts2.Core.Models.Powers;

namespace GoodFriend;

/// <summary>你拿，你拿：根据双方对药瓶的选择结算。</summary>
public sealed class GfOfferBottle() : TeammateCard(1, CardType.Skill, CardRarity.Uncommon)
{
    // 双方都让时，每人获得的原版「下回合能量」层数。
    private const int MutualPassStacks = 1;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    /// <summary>各自看到以自己为视角的两张选项牌，两人选完才结算。</summary>
    private static Task<CardModel?> ChooseBottle(PlayerChoiceContext ctx, Player chooser)
    {
        var combat = chooser.Creature.CombatState!;
        return ChoicePreviewCard.Pick(ctx, chooser, [combat.CreateCard<GfTake>(chooser), combat.CreateCard<GfYield>(chooser)]);
    }

    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player friend)
    {
        // 使用这次博弈的首个选项编号关联两人的动画回执，重打同一张牌也能区分。
        uint choiceId = BottleShatterSync.NextChoiceId(Owner);
        var mine = await ChooseBottle(ctx, Owner);
        if (mine == null) return;
        var theirs = await ChooseBottle(ctx, friend);
        if (theirs == null) return;

        if (mine is GfYield && theirs is GfYield)
        {
            await PowerCmd.Apply<EnergyNextTurnPower>(ctx, Owner.Creature, MutualPassStacks, Owner.Creature, this);
            await PowerCmd.Apply<EnergyNextTurnPower>(ctx, friend.Creature, MutualPassStacks, Owner.Creature, this);
        }
        else if (mine is GfTake && theirs is GfTake)
        {
            if (!await BottleShatterSync.WaitForPlayers(Owner, friend, choiceId,
                    () => BottleShatterPresentation.Play(Owner))) return;
            await Hit(ctx, Owner.Creature, 2);
            await Hit(ctx, friend.Creature, 2);
            foreach (var enemy in CombatState!.Enemies.Where(c => c.IsAlive).ToArray()) await Hit(ctx, enemy, 8);
        }
        else await PlayerCmd.GainEnergy(2, mine is GfTake ? Owner : friend);
    }
    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}
