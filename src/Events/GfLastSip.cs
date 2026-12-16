using Godot;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Runs;

namespace GoodFriend;

/// <summary>各端只显示提交进度，最后一人选定后，按固定座次发奖并公布实际结果。</summary>
public sealed class GfLastSip : IndividualFriendEvent
{
    private SoupChoice _choice;
    private Action? _restoreCursors;

    /// <summary>只有本机展示的事件副本接管队友光标。原版继续同步输入并管理各个光标的可见性。</summary>
    public override void OnRoomEnter()
    {
        base.OnRoomEnter();
        if (IsFinished || _restoreCursors != null || Node is not { } layout
            || NGame.Instance?.RemoteCursorContainer is not { } cursors) return;

        var input = RunManager.Instance.InputSynchronizer;
        ulong localId = Participant.NetId;
        float? savedAlpha = null;

        // 仅切换队友光标层的透明度，保留原版显示开关，包括玩家在等待期间修改的设置。
        void HideCursors(bool hide)
        {
            if (hide == savedAlpha.HasValue || !GodotObject.IsInstanceValid(cursors)) return;
            var color = cursors.Modulate;
            if (hide) savedAlpha = color.A;
            color.A = hide ? 0f : savedAlpha.GetValueOrDefault();
            cursors.Modulate = color;
            if (!hide) savedAlpha = null;
        }

        // 房间刚加载时可能尚未同步界面类型。打开地图等其他界面时沿用原版显示规则。
        void Refresh(ulong playerId)
        {
            if (playerId == localId)
                HideCursors(input.GetScreenType(localId) is NetScreenType.Room or NetScreenType.None);
        }

        // 中途退回菜单可能跳过正常结算，事件节点退出时也要解除监听并还原显示。
        void Restore()
        {
            _restoreCursors = null;
            input.StateChanged -= Refresh;
            if (GodotObject.IsInstanceValid(layout)) layout.TreeExiting -= Restore;
            HideCursors(false);
        }

        _restoreCursors = Restore;
        layout.TreeExiting += Restore;
        input.StateChanged += Refresh;
        Refresh(localId);
    }

    protected override IReadOnlyList<EventOption> GenerateInitialOptions() =>
    [
        new EventOption(this, () => Submit(SoupChoice.Drink), InitialOptionKey("DRINK")),
        new EventOption(this, () => Submit(SoupChoice.Wash), InitialOptionKey("WASH")),
        TakePotOption()
    ];

    // 低血量玩家仍能看见端锅选项和锁定原因，所有玩家的选项下标保持一致。
    private EventOption TakePotOption()
    {
        var option = FriendRules.CanTakePot(Participant.Creature.CurrentHp)
            ? new EventOption(this, () => Submit(SoupChoice.Take), InitialOptionKey("TAKE"), HoverTipFactory.FromRelic<GfEmptyPot>())
            : new EventOption(this, null, InitialOptionKey("TAKE_LOCKED"));
        option.Description.Add("PotDamage", FriendRules.PotContestDamage);
        return option;
    }

    protected override void SetInitialEventState(bool isPreFinished)
    {
        base.SetInitialEventState(isPreFinished);
        Participant.Creature.CurrentHpChanged += RefreshPotOption;
    }

    // 选择前若生命值跨过门槛，保留当前页面的队友进度，只重建未提交的选项。
    private void RefreshPotOption(int previousHp, int currentHp)
    {
        if (_choice == SoupChoice.Pending && !IsFinished && Description != null
            && FriendRules.CanTakePot(previousHp) != FriendRules.CanTakePot(currentHp))
            SetEventState(Description, GenerateInitialOptions());
    }

    protected override void OnEventFinished()
    {
        _restoreCursors?.Invoke();
        Participant.Creature.CurrentHpChanged -= RefreshPotOption;
        base.OnEventFinished();
    }

    protected override Task SkipAbsent(ulong id) =>
        Party<GfLastSip>().FirstOrDefault(e => e.Participant.NetId == id)?.Submit(SoupChoice.Skipped)
        ?? Task.CompletedTask;

    private async Task Submit(SoupChoice choice)
    {
        if (_choice != SoupChoice.Pending || IsFinished) return;
        // 页面刷新前的旧回调也必须按提交时的生命值判断。
        if (choice == SoupChoice.Take && !FriendRules.CanTakePot(Participant.Creature.CurrentHp)) return;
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

        // 最后一票可能来自远端。全员选定后立即恢复本机光标层，不必等待发奖动画。
        foreach (var member in participants) member._restoreCursors?.Invoke();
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
