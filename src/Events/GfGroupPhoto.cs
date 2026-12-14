using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs;

namespace GoodFriend;

/// <summary>按原版共享投票选定同一个摄影师；每个事件副本只发放所属玩家的奖励。</summary>
public sealed class GfGroupPhoto : FriendEvent
{
    public override bool IsShared => true;
    public override bool IsAllowed(IRunState runState) => base.IsAllowed(runState)
        && runState.Players.All(p => p.Deck.Cards.Any(c => c.IsUpgradable));

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        var options = new List<EventOption>();
        foreach (var player in Participant.RunState.Players)
        {
            var option = new EventOption(this, () => TakePhoto(player), InitialOptionKey("CAMERA"),
                HoverTipFactory.FromRelic<GfPhotographer>());
            option.Title.Add("Name", NameOf(player));
            option.Description.Add("Name", NameOf(player));
            options.Add(option.ThatHasDynamicTitle());
        }
        options.Add(new EventOption(this, Selfie, InitialOptionKey("STONE")));
        return options;
    }

    private async Task TakePhoto(Player photographer)
    {
        if (Participant == photographer)
            await RelicCmd.Obtain<GfPhotographer>(Participant);
        else
        {
            var prefs = new CardSelectorPrefs(CardSelectorPrefs.UpgradeSelectionPrompt, 1);
            foreach (var card in await CardSelectCmd.FromDeckForUpgrade(Participant, prefs))
            {
                EventCardMarks.Record(card);
                CardCmd.Upgrade(card, CardPreviewStyle.EventLayout);
            }
        }
        var ending = Page("PHOTO");
        ending.Add("Name", NameOf(photographer));
        SetEventFinished(ending);
    }

    private async Task Selfie()
    {
        await CreatureCmd.Heal(Participant.Creature, FriendRules.SelfieHeal);
        SetEventFinished(Page("STONE"));
    }
}
