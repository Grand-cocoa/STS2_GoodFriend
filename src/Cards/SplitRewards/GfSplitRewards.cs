using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Powers;

namespace GoodFriend;

/// <summary>你分我挑：生成两个包裹，让队友选择如何分配奖励。</summary>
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
