using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;

namespace GoodFriend;

/// <summary>只在选项界面展示的临时牌，由原版选择器同步玩家的选择。</summary>
public abstract class ChoicePreviewCard(CardType type = CardType.Skill) : TransientCard(0, type, TargetType.Self)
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

/// <summary>借款选择只向出借者展示，选项使用自己的插画和牌面说明。</summary>
public sealed class GfLend : ChoicePreviewCard { }
public sealed class GfDecline : ChoicePreviewCard { }

/// <summary>两人同时拿药瓶时展示的结果牌，使用药瓶摔碎的插画。</summary>
public sealed class GfShatter : ChoicePreviewCard { }

// 三张猜牌选项使用各自的卡牌编号加载标题和插画，牌型用于判定猜测结果。
public sealed class GfGuessAttack() : ChoicePreviewCard(CardType.Attack) { }
public sealed class GfGuessSkill() : ChoicePreviewCard(CardType.Skill) { }
public sealed class GfGuessPower() : ChoicePreviewCard(CardType.Power) { }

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
    // 每笔借款由出借者支付 1 点，借款人立即获得 2 点；下回合归还本金。
    private const int Principal = 1;
    private const int BorrowerGain = 2;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(4, ValueProp.Move)];

    /// <summary>悬停母牌时从借款人的视角展示结果，拒绝的格挡按原版牌面规则预览。</summary>
    protected override IEnumerable<IHoverTip> ExtraHoverTips
    {
        get
        {
            var agree = new LocString("cards", "GF_BORROW.agreeDescription");
            agree.Add("energyPrefix", EnergyIconHelper.GetPrefix(this));
            yield return new HoverTip(new LocString("cards", "GF_BORROW.agreeTitle"), agree);

            var decline = new LocString("cards", "GF_BORROW.declineDescription");
            var preview = DynamicVars.Clone(this);
            if (IsMutable) UpdateDynamicVarPreview(CardPreviewMode.Normal, null, preview);
            decline.Add(preview.Block);
            yield return new HoverTip(new LocString("cards", "GF_BORROW.declineTitle"), decline);
        }
    }

    protected override bool CanTargetTeammate(Player teammate) => teammate.PlayerCombatState?.Energy >= Principal;
    protected override bool IsPlayable => CombatState?.Players.Any(p => GetTeammate(p.Creature) != null) == true;
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player friend)
    {
        var combat = CombatState!;
        var choice = await ChoicePreviewCard.Pick(ctx, friend,
            [combat.CreateCard<GfLend>(friend), combat.CreateCard<GfDecline>(friend)]);
        if (choice == null) return;
        if (choice is GfLend && CanTargetTeammate(friend))
        {
            await PlayerCmd.LoseEnergy(Principal, friend);
            await PlayerCmd.GainEnergy(BorrowerGain, Owner);
            await PowerCmd.Apply<EnergyNextTurnPower>(ctx, Owner.Creature, -Principal, Owner.Creature, this);
            await PowerCmd.Apply<EnergyNextTurnPower>(ctx, friend.Creature, Principal, Owner.Creature, this);
        }
        else await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play);

        // 借款选择结算完毕后，升级版让出牌者和被询问的队友各抽一张。
        if (IsUpgraded)
        {
            await CardPileCmd.Draw(ctx, Owner);
            await CardPileCmd.Draw(ctx, friend);
        }
    }
}

/// <summary>包裹的三种奖励按此顺序结算：能量、抽牌、格挡。</summary>
internal enum PackageReward { Energy, Draw, Block }

/// <summary>包裹正文根据本次实际分配的奖励生成，两张选项共用母牌插画。</summary>
public abstract class RewardPackageCard : ChoicePreviewCard
{
    internal PackageReward[] Rewards { get; set; } = [];
    internal int BlockAmount { get; set; } = GfSplitRewards.RewardBlock;
    public override string Art => "GF_SPLIT_REWARDS";

    protected override void AddExtraArgsToDescription(LocString description)
    {
        base.AddExtraArgsToDescription(description);
        description.Add("Contents", string.Join("\n", Rewards.Select(RewardText)));
    }

    private string RewardText(PackageReward reward)
    {
        var line = new LocString("card_selection", "GOOD_FRIEND." + reward.ToString().ToLowerInvariant());
        GfSplitRewards.AddRewardValues(line, BlockAmount);
        line.Add("energyPrefix", EnergyIconHelper.GetPrefix(this));
        return line.GetFormattedText();
    }
}

public sealed class GfFirstPackage : RewardPackageCard { }
public sealed class GfSecondPackage : RewardPackageCard { }

public sealed class GfSplitRewards() : TeammateCard(2, CardType.Skill, CardRarity.Rare)
{
    // 母牌显示基础奖励；格挡在选定队友后按其敏捷确定。
    private const int RewardEnergy = 2;
    private const int RewardDraw = 2;
    internal const int RewardBlock = 6;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];

    internal static void AddRewardValues(LocString text, int blockAmount)
    {
        text.Add(nameof(RewardEnergy), RewardEnergy);
        text.Add(nameof(RewardDraw), RewardDraw);
        text.Add(nameof(RewardBlock), blockAmount);
    }

    protected override void AddExtraArgsToDescription(LocString description)
    {
        base.AddExtraArgsToDescription(description);
        AddRewardValues(description, RewardBlock);
    }

    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player friend)
    {
        var rewards = Enum.GetValues<PackageReward>();
        var solo = Owner.RunState.Rng.CombatCardSelection.NextItem(rewards);
        var combat = CombatState!;
        var first = combat.CreateCard<GfFirstPackage>(friend);
        var second = combat.CreateCard<GfSecondPackage>(friend);
        // 在显示选项前锁定格挡，发奖时沿用该值，避免抽牌效果改变敏捷或重复加成。
        int blockAmount = Math.Max(0, RewardBlock + friend.Creature.GetPowerAmount<DexterityPower>());
        first.BlockAmount = second.BlockAmount = blockAmount;
        first.Rewards = [solo];
        second.Rewards = rewards.Where(reward => reward != solo).ToArray();
        if (await ChoicePreviewCard.Pick(ctx, friend, [first, second]) is not RewardPackageCard chosen
            || (chosen != first && chosen != second)) return;

        // 按队友实际选中的包裹分配；其余奖励归出牌者。
        foreach (var reward in rewards)
        {
            var recipient = chosen.Rewards.Contains(reward) ? friend : Owner;
            switch (reward)
            {
                case PackageReward.Energy: await PlayerCmd.GainEnergy(RewardEnergy, recipient); break;
                case PackageReward.Draw: await CardPileCmd.Draw(ctx, RewardDraw, recipient); break;
                case PackageReward.Block:
                    // 按包裹展示时锁定的格挡发放，避免重复计算敏捷。
                    await CreatureCmd.GainBlock(recipient.Creature, blockAmount, ValueProp.Unpowered, null);
                    break;
            }
        }
        Rules.NextDraw(chosen == second ? friend : Owner, -1);
    }
    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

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
