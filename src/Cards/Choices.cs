using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;

namespace GoodFriend;

/// <summary>只在选项界面展示的临时牌，由原版选择器同步玩家的选择。</summary>
public abstract class ChoicePreviewCard() : TransientCard(0, CardType.Skill, TargetType.Self)
{
    protected sealed override bool IsPlayable => false;

    /// <summary>选项关闭后移除所有预览牌，避免它们留在本场战斗中。</summary>
    internal static async Task<CardModel?> Pick(PlayerChoiceContext ctx, Player chooser, IReadOnlyList<CardModel> options)
    {
        try
        {
            return await CardSelectCmd.FromChooseACardScreen(ctx, options, chooser);
        }
        finally
        {
            foreach (CardModel preview in options) chooser.Creature.CombatState?.RemoveCard(preview);
        }
    }
}

/// <summary>「拿」选项，按自己的卡牌编号加载插画及两种结果的说明。</summary>
public sealed class GfTake : ChoicePreviewCard { }

/// <summary>「让」选项，按自己的卡牌编号加载插画及两种结果的说明。</summary>
public sealed class GfYield : ChoicePreviewCard { }

/// <summary>两人同时拿药瓶时展示的结果牌，使用药瓶摔碎的插画。</summary>
public sealed class GfShatter : ChoicePreviewCard { }

public sealed class GfChoice() : ChoicePreviewCard
{
    private string? _caption;
    private string? _art;
    public override string Title => _caption ?? base.Title;
    public override string Art => _art ?? "GF_OFFER_BOTTLE";

    internal static string Text(string key) => new LocString("card_selection", "GOOD_FRIEND." + key).GetFormattedText();

    internal static async Task<int> Choose(PlayerChoiceContext ctx, Player chooser, string art,
        IReadOnlyList<string> captions, IReadOnlyList<string>? optionArt = null)
    {
        var options = captions.Select((label, index) =>
        {
            var card = chooser.Creature.CombatState!.CreateCard<GfChoice>(chooser);
            card._caption = label;
            card._art = optionArt?[index] ?? art;
            return (CardModel)card;
        }).ToList();
        CardModel? picked = await Pick(ctx, chooser, options);
        return picked == null ? -1 : options.IndexOf(picked);
    }
}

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

public sealed class GfBorrow() : TeammateCard(0, CardType.Skill, CardRarity.Uncommon)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override bool CanTargetTeammate(Player teammate) => teammate.PlayerCombatState?.Energy >= 1;
    protected override bool IsPlayable => CombatState?.Players.Any(p => GetTeammate(p.Creature) != null) == true;
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player friend)
    {
        if (friend.PlayerCombatState?.Energy >= 1 && await GfChoice.Choose(ctx, friend, Art,
                [GfChoice.Text("lend"), GfChoice.Text("decline")], optionArt: ["GF_LEND", "GF_DECLINE"]) == 0 && friend.PlayerCombatState.Energy >= 1)
        {
            await PlayerCmd.LoseEnergy(1, friend);
            await PlayerCmd.GainEnergy(2, Owner);
            Rules.NextEnergy(Owner, -1);
            Rules.NextEnergy(friend, 1);
            if (IsUpgraded) await CardPileCmd.Draw(ctx, friend);
        }
        else await Block(Owner, 4, play);
    }
}

public sealed class GfSplitRewards() : TeammateCard(2, CardType.Skill, CardRarity.Rare)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player friend)
    {
        int solo = Owner.RunState.Rng.CombatCardSelection.NextInt(3);
        int[] pair = Enumerable.Range(0, 3).Where(i => i != solo).ToArray();
        string[] labels = [GfChoice.Text("energy"), GfChoice.Text("draw"), GfChoice.Text("block")];
        int choice = await GfChoice.Choose(ctx, friend, Art, [labels[solo], string.Join(" + ", pair.Select(i => labels[i]))]);
        Player single = choice == 0 ? friend : Owner;
        Player both = choice == 0 ? Owner : friend;
        for (int reward = 0; reward < 3; reward++)
        {
            var recipient = reward == solo ? single : both;
            switch (reward)
            {
                case 0: await PlayerCmd.GainEnergy(2, recipient); break;
                case 1: await CardPileCmd.Draw(ctx, 2, recipient); break;
                case 2: await Block(recipient, 6); break;
            }
        }
        Rules.NextDraw(both, -1);
    }
    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

public sealed class GfQuiz() : TeammateCard(0, CardType.Skill, CardRarity.Uncommon)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player friend)
    {
        CardType[] types = [CardType.Attack, CardType.Skill, CardType.Power];
        int guess = await GfChoice.Choose(ctx, Owner, Art,
            [GfChoice.Text("attack"), GfChoice.Text("skill"), GfChoice.Text("power")]);
        CardModel? drawn = friend.Creature.IsAlive ? await CardPileCmd.Draw(ctx, friend) : null;
        if (guess >= 0 && drawn?.Type == types[guess])
        {
            if (!drawn.EnergyCost.CostsX) drawn.EnergyCost.AddThisTurn(-2);
            if (IsUpgraded) await CardPileCmd.Draw(ctx, friend);
        }
        else
        {
            var dazed = CombatState!.CreateCard<Dazed>(Owner);
            await CardPileCmd.AddGeneratedCardToCombat(dazed, PileType.Draw, Owner, CardPilePosition.Top);
        }
    }
}
