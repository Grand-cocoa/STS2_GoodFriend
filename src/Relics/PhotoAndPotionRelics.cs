using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace GoodFriend;

/// <summary>每张合影牌的实际打出都计入摄影师的进度，存档只需保留未满三次的余数。</summary>
public sealed class GfPhotographer : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Event;
    public override bool ShowCounter => true;
    public override int DisplayAmount => GfPhotoPlays;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [EventCardMarks.RecordedTip()];

    [SavedProperty]
    public int GfPhotoPlays { get; private set; }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (!EventCardMarks.IsRecorded(cardPlay.Card) || !Owner.Creature.IsAlive) return;
        GfPhotoPlays = (GfPhotoPlays + 1) % FriendRules.PhotoThreshold;
        InvokeDisplayAmountChanged();
        if (GfPhotoPlays != 0) return;
        Flash();
        await PlayerCmd.GainEnergy(1, Owner);
    }
}

/// <summary>队友每真正使用一次药水，端走锅的人就能回复生命。</summary>
public sealed class GfEmptyPot : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Event;

    public override async Task AfterPotionUsed(PotionModel potion, Creature? target)
    {
        if (potion.Owner == Owner || !Owner.Creature.IsAlive) return;
        Flash();
        await CreatureCmd.Heal(Owner.Creature, 2);
    }
}

/// <summary>瓶盖跨战斗保留。药水栏满时先记账，持有者用药或丢弃药水后再兑换。</summary>
public sealed class GfCapCollector : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Uncommon;
    public override bool ShowCounter => true;
    public override int DisplayAmount => GfBottleCaps;
    private bool _redeeming;

    [SavedProperty]
    public int GfBottleCaps { get; private set; }

    public override Task AfterPotionUsed(PotionModel potion, Creature? target)
    {
        if (potion.Owner != Owner)
        {
            GfBottleCaps++;
            InvokeDisplayAmountChanged();
        }
        return Redeem();
    }

    public override Task AfterPotionDiscarded(PotionModel potion) =>
        potion.Owner == Owner ? Redeem() : Task.CompletedTask;

    public override Task AfterRoomEntered(AbstractRoom room) => Redeem();

    private async Task Redeem()
    {
        if (_redeeming || !Owner.Creature.IsAlive) return;
        _redeeming = true;
        try
        {
            while (GfBottleCaps >= FriendRules.CapThreshold && Owner.HasOpenPotionSlots)
            {
                // 使用原版战斗内外各自的药水池和同步随机数，成功入栏后才扣瓶盖。
                var potion = Owner.Creature.CombatState != null
                    ? PotionFactory.CreateRandomPotionInCombat(Owner, Owner.RunState.Rng.CombatPotionGeneration)
                    : PotionFactory.CreateRandomPotionOutOfCombat(Owner, Owner.PlayerRng.NonCombatGeneration);
                if (!(await PotionCmd.TryToProcure(potion.ToMutable(), Owner)).success) break;
                GfBottleCaps -= FriendRules.CapThreshold;
                InvokeDisplayAmountChanged();
                Flash();
            }
        }
        finally
        {
            _redeeming = false;
        }
    }
}
