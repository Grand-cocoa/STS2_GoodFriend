using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;

namespace GoodFriend;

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
