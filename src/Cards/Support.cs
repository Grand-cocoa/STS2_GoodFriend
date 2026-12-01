using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Hooks;

namespace GoodFriend;

public sealed class GfWorkCover() : TeammateCard(1, CardType.Skill, CardRarity.Uncommon)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player insured)
    {
        await Hit(ctx, Owner.Creature, 1, true);
        if (insured.Creature.IsAlive && !Rules.PaidWorkers.Contains(insured) && !insured.Creature.HasPower<GfWorkPolicy>())
            await PowerCmd.Apply<GfWorkPolicy>(ctx, insured.Creature, IsUpgraded ? 2 : 1, Owner.Creature, this);
    }
}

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

public sealed class GfDontGreed() : TeammateCard(1, CardType.Skill, CardRarity.Uncommon)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(8, ValueProp.Move)];
    // 悬停时直接展示队友会拿到的普通或升级攻击牌。
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromCard<GfOneTap>(IsUpgraded)];
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player player)
    {
        await CreatureCmd.GainBlock(player.Creature, DynamicVars.Block, play);
        for (int n = 0; n < 2; n++)
        {
            var stab = CombatState!.CreateCard<GfOneTap>(player);
            if (IsUpgraded) CardCmd.Upgrade(stab);
            await CardPileCmd.AddGeneratedCardToCombat(stab, PileType.Hand, Owner);
        }
    }
}

public sealed class GfLightsOut() : FriendCard(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self)
{
    // 单人和多人留费的基础格挡分别计算，只有前者随卡牌升级。
    internal const int SoloBlock = 8;
    internal const int GroupBlock = 4;
    internal const int VulnerableAmount = 1;
    internal const string SharedBlock = "SharedBlock";
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new BlockVar(SoloBlock, ValueProp.Move), new BlockVar(SharedBlock, GroupBlock, ValueProp.Move),
            new IntVar(nameof(VulnerableAmount), VulnerableAmount)];
    protected override Task OnPlay(PlayerChoiceContext ctx, CardPlay play) => GfLightsOutPower.Apply(ctx, play);
    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(2);
}

public sealed class GfSameHere() : TeammateCard(1, CardType.Power, CardRarity.Uncommon)
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(5, ValueProp.Move)];
    protected override Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player teammate)
    {
        // 每张牌按出牌者当时的格挡修正计入配对。兑现时直接发放这个整数，不再重复加敏捷。
        var block = DynamicVars.Block;
        int amount = (int)Hook.ModifyBlock(CombatState!, Owner.Creature, block.BaseValue, block.Props, this, null, out _);
        return PowerCmd.Apply<GfEchoPower>(ctx, teammate.Creature, amount, Owner.Creature, this);
    }
    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(1);
}

public sealed class GfKeyboard() : TeammateCard(1, CardType.Skill, CardRarity.Rare)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [KeyboardMark.Hover(IsUpgraded)];
    protected override bool IsPlayable => Owner.PlayerCombatState?.Hand.Cards.Any(c => c.Type == CardType.Attack) == true;
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player recipient)
    {
        var chosen = await CardSelectCmd.FromHandForDiscard(ctx, Owner,
            new CardSelectorPrefs(CardSelectorPrefs.DiscardSelectionPrompt, 1), c => c.Type == CardType.Attack, this);
        if (chosen.FirstOrDefault() is not { } original) return;
        await CardCmd.Discard(ctx, original);
        var copy = original.CreateCloneForPlayer(recipient);
        CardCmd.ApplyKeyword(copy, CardKeyword.Ethereal, CardKeyword.Exhaust);
        copy.SetToFreeThisTurn();
        await Rules.GiveKeyboardCopy(Owner, recipient, copy, IsUpgraded);
    }
}

public sealed class GfInsurance() : TeammateCard(2, CardType.Skill, CardRarity.Rare)
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player teammate)
        => PowerCmd.Apply<GfDeathPolicy>(ctx, teammate.Creature, Level(1, 2), Owner.Creature, this);
}

public sealed class GfSavePotion() : TeammateCard(1, CardType.Skill, CardRarity.Uncommon)
{
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(8, ValueProp.Move), new CardsVar(1)];
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player friend)
    {
        await CreatureCmd.GainBlock(friend.Creature, DynamicVars.Block, play);
        await PowerCmd.Apply<GfSavePotionPower>(ctx, friend.Creature, DynamicVars.Cards.BaseValue, Owner.Creature, this);
    }
    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(3);
}

public sealed class GfBigSpender() : FriendCard(1, CardType.Power, CardRarity.Uncommon, TargetType.Self)
{
    protected override async Task OnPlay(PlayerChoiceContext ctx, CardPlay play)
    {
        Rules.ApplauseCards.Add(new(Owner, IsUpgraded));
        await PowerCmd.Apply<GfApplausePower>(ctx, Owner.Creature, 1, Owner.Creature, this);
    }
}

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

public sealed class GfLogOff() : TeammateCard(0, CardType.Skill, CardRarity.Rare)
{
    // 与《华丽收场》一样，只在原版检查卡牌是否可打出时判断门槛，此时尚未支付 X 费。
    private const int MinimumEnergy = 1;
    protected override bool IsPlayable => Owner.PlayerCombatState?.Energy >= MinimumEnergy;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new IntVar(nameof(MinimumEnergy), MinimumEnergy)];
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    protected override bool HasEnergyCostX => true;
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player recipient)
    {
        await PlayerCmd.GainEnergy(ResolveEnergyXValue() + 1, recipient);
        await CardPileCmd.Draw(ctx, Level(1, 2), recipient);
        PlayerCmd.EndTurn(Owner, canBackOut: false);
    }
}
