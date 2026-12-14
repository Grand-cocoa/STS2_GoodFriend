using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;

namespace GoodFriend;

/// <summary>各端只显示提交进度，最后一人选定后，按固定座次发奖并公布实际结果。</summary>
public sealed class GfLastSip : IndividualFriendEvent
{
    private SoupChoice _choice;

    protected override IReadOnlyList<EventOption> GenerateInitialOptions() =>
    [
        new EventOption(this, () => Submit(SoupChoice.Drink), InitialOptionKey("DRINK")),
        new EventOption(this, () => Submit(SoupChoice.Wash), InitialOptionKey("WASH")),
        new EventOption(this, () => Submit(SoupChoice.Take), InitialOptionKey("TAKE"), HoverTipFactory.FromRelic<GfEmptyPot>())
    ];

    protected override Task SkipAbsent(ulong id) =>
        Party<GfLastSip>().FirstOrDefault(e => e.Participant.NetId == id)?.Submit(SoupChoice.Skipped)
        ?? Task.CompletedTask;

    private async Task Submit(SoupChoice choice)
    {
        if (_choice != SoupChoice.Pending || IsFinished) return;
        _choice = choice;
        var participants = Party<GfLastSip>().Where(e => !e.IsFinished).ToArray();
        if (participants.Any(e => e._choice == SoupChoice.Pending))
        {
            string names = string.Join("、", participants.Where(e => e._choice != SoupChoice.Pending).Select(e => e.Nickname));
            foreach (var member in participants)
            {
                var description = member.Page("WAIT");
                description.Add("Story", member.InitialDescription);
                description.Add("Names", names);
                member.SetEventState(description, member._choice == SoupChoice.Pending
                    ? member.GenerateInitialOptions() : [member.Waiting("WAIT")]);
            }
            return;
        }

        int drinkers = participants.Count(e => e._choice == SoupChoice.Drink);
        int takers = participants.Count(e => e._choice == SoupChoice.Take);
        var rows = new List<string>();
        try
        {
            foreach (var member in participants)
                rows.Add(await member.GrantReward(FriendRules.Meal(member._choice, drinkers, takers)));

            string ending = takers switch
            {
                > 1 => "SPILL",
                1 => "TAKEN",
                _ when drinkers == 0 => "WASH",
                _ when drinkers == 1 => "ONE",
                _ => "MANY"
            };
            var story = Page(ending);
            if (ending == "ONE") story.Add("Name", participants.Single(e => e._choice == SoupChoice.Drink).Nickname);
            if (ending == "TAKEN") story.Add("Name", participants.Single(e => e._choice == SoupChoice.Take).Nickname);
            var result = Page("RESULT");
            result.Add("Story", story);
            result.Add("Results", string.Join("\n", rows));
            foreach (var member in participants) member.SetEventFinished(result);
        }
        catch
        {
            // 一次选项回调驱动全队，异常时一起解锁离开按钮。
            foreach (var member in participants.Where(e => !e.IsFinished)) member.FinishAfterFault();
            throw;
        }
    }

    private async Task<string> GrantReward(SoupReward reward)
    {
        var body = Participant.Creature;
        int beforeHp = body.CurrentHp;
        int beforeGold = Participant.Gold;
        if (reward.GetsPot) await RelicCmd.Obtain<GfEmptyPot>(Participant);
        if (reward.Gold > 0) await PlayerCmd.GainGold(reward.Gold, Participant);
        if (reward.Health > 0) await CreatureCmd.Heal(body, reward.Health);
        if (reward.Health < 0)
            await CreatureCmd.Damage(new BlockingPlayerChoiceContext(), body, -reward.Health,
                ValueProp.Unpowered | ValueProp.Unblockable, null, null, null);

        string key = reward.GetsPot ? "POT" : _choice.ToString().ToUpperInvariant();
        var row = new LocString("events", $"{Id.Entry}.results.{key}");
        row.Add("Name", Nickname);
        row.Add("Amount", _choice == SoupChoice.Wash ? Participant.Gold - beforeGold : Math.Abs(body.CurrentHp - beforeHp));
        return row.GetFormattedText();
    }
}
