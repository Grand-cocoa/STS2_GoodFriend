using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.HoverTips;

namespace GoodFriend;

/// <summary>每名玩家各持有自己的寄存单。认领以队伍座次为准，同名卡牌也能精确追溯到原主。</summary>
public sealed class GfLostProperty : IndividualFriendEvent
{
    private enum Step { Choosing, SelectingCard, Deposited, Watching, Claiming, Submitted, Absent, Settling, Accepting }
    private Step _step;
    private CardModel? _deposit;
    private string? _depositTitle;
    private GfLostProperty? _claim;
    private bool _tookGold;
    private int _gold;
    private string? _received;
    private bool _returned;
    private bool _duplicate;
    private TaskCompletionSource? _counterReady;
    private CancellationTokenSource? _selection;
    private Action? _nextChoice;
    internal bool GoldShown { get; private set; }

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        // 沿用原版可移除限制，避免通过柜台丢掉永恒牌。
        var drop = new EventOption(this, Participant.Deck.Cards.Any(c => c.IsRemovable) ? Deposit : null,
            InitialOptionKey("DROP"));
        return [drop, new EventOption(this, TakeGold, InitialOptionKey("GOLD"))];
    }

    private async Task Deposit()
    {
        var prefs = new CardSelectorPrefs(new LocString("card_selection", "GF_DEPOSIT"), 1);
        _step = Step.SelectingCard;
        using var selection = new CancellationTokenSource();
        _selection = selection;
        try
        {
            var cards = await CardSelectCmd.FromDeckGeneric(Participant, prefs, c => c.IsRemovable)
                .WaitAsync(selection.Token);
            if (_step != Step.SelectingCard) return;
            _deposit = cards.SingleOrDefault();
        }
        catch (OperationCanceledException) when (selection.IsCancellationRequested)
        {
            return;
        }
        finally
        {
            _selection = null;
        }
        if (_deposit == null)
        {
            _step = Step.Choosing;
            SetEventState(InitialDescription, GenerateInitialOptions());
            return;
        }
        _depositTitle = _deposit.Title;
        _step = Step.Deposited;
        await JoinCounter();
    }

    private async Task TakeGold()
    {
        int before = Participant.Gold;
        await PlayerCmd.GainGold(FriendRules.LostGold, Participant);
        if (_step != Step.Choosing) return;
        _gold = Participant.Gold - before;
        _tookGold = true;
        _step = Step.Watching;
        var ready = JoinCounter();
        GoldShown = true;
        await ready;
    }

    private LocString CurrentStory => Page(_tookGold ? "GOLD" : "COUNTER");

    private Task JoinCounter()
    {
        _counterReady = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        SetEventState(_tookGold ? Page("GOLD") : InitialDescription, [Waiting("DROP")]);
        return OpenWhenReady();
    }

    // 某一端仍在播放交牌动画时，原版会把提前抵达的下一页选择排在本次任务之后。
    private async Task OpenWhenReady()
    {
        var party = Party<GfLostProperty>().Where(e => !e.IsFinished).ToArray();
        if (party.Any(e => e._step is Step.Choosing or Step.SelectingCard))
        {
            if (_counterReady != null) await _counterReady.Task;
            return;
        }
        var offers = party.Where(e => e._deposit != null).ToArray();
        try
        {
            if (offers.Length < 2)
            {
                await Settle(party);
                return;
            }
            foreach (var member in party)
            {
                if (member._step == Step.Absent) continue;
                bool watch = member._step == Step.Watching;
                if (!watch) member._step = Step.Claiming;
                var options = offers.Where(o => o != member).Select(o => member.CounterOption(o, watch)).ToList();
                options.Add(watch ? member.Waiting("CLAIM")
                    : new EventOption(member, () => member.Claim(null), $"{member.Id.Entry}.pages.COUNTER.options.PASS"));
                member.SetEventState(member.CurrentStory, options);
            }
            foreach (var member in offers) member.PlayQueuedChoice();
        }
        finally
        {
            foreach (var member in party) member._counterReady?.TrySetResult();
        }
    }

    private EventOption CounterOption(GfLostProperty offer, bool watch)
    {
        var card = offer._deposit!;
        string key = $"{Id.Entry}.pages.COUNTER.options.{(watch ? "WATCH" : "CLAIM")}";
        var option = new EventOption(this, watch ? null : () => Claim(offer), key,
            HoverTipFactory.FromCardWithCardHoverTips(card, card.IsUpgradable));
        option.Description.Add("Name", offer.Nickname);
        option.Description.Add("Card", card.Title);
        return option;
    }

    private Task Claim(GfLostProperty? offer)
    {
        if (_step != Step.Claiming) return Task.CompletedTask;
        _claim = offer;
        _step = Step.Submitted;
        SetEventState(CurrentStory, [Waiting("CLAIM")]);
        var party = Party<GfLostProperty>().Where(e => !e.IsFinished).ToArray();
        return party.Any(e => e._step == Step.Claiming) ? Task.CompletedTask : Settle(party);
    }

    protected override Task SkipAbsent(ulong id)
    {
        var absent = Party<GfLostProperty>().FirstOrDefault(e => e.Participant.NetId == id);
        if (absent == null || absent.IsFinished) return Task.CompletedTask;
        if (absent._step == Step.Claiming) return absent.Claim(null);
        if (absent._step is not (Step.Choosing or Step.SelectingCard)) return Task.CompletedTask;
        absent._step = Step.Absent;
        absent._selection?.Cancel();
        return absent.OpenWhenReady();
    }

    // 旧版原生事件同步器只发送选项下标，选牌或入包动画期间抵达的下一页操作需要稍后执行。
    internal bool QueueIfBusy(Action choose)
    {
        if (_step is not (Step.SelectingCard or Step.Deposited or Step.Submitted or Step.Settling)) return false;
        _nextChoice ??= choose;
        return true;
    }

    private void PlayQueuedChoice()
    {
        var choose = _nextChoice;
        _nextChoice = null;
        choose?.Invoke();
    }

    private static async Task Settle(GfLostProperty[] party)
    {
        foreach (var member in party) member._step = Step.Settling;
        try
        {
            // 按原主座次依次交割，先复制其完整存档，再移除原牌。自己的牌是否退回独立判定。
            foreach (var owner in party.Where(e => e._deposit != null))
                await owner.Distribute(party.Where(e => e._claim == owner).ToArray());
            string summary = string.Join("\n", party.Select(e => e.ResultLine()));
            foreach (var member in party) member.Finish(summary);
        }
        catch
        {
            foreach (var member in party.Where(e => !e.IsFinished)) member.FinishAfterFault();
            throw;
        }
    }

    private async Task Distribute(GfLostProperty[] claimants)
    {
        var original = _deposit!;
        var snapshot = original.ToSerializable();
        int delivered = 0;
        foreach (var recipient in claimants)
        {
            // 每人重新从原件还原，保留原附魔、合照标签及升级等级，复制品之间不共享可变对象。
            var card = Participant.RunState.LoadCard(snapshot, recipient.Participant);
            if (card.IsUpgradable) CardCmd.Upgrade(card, CardPreviewStyle.None);
            if (claimants.Length > 1) EventCardMarks.MarkDuplicate(card);
            var result = await CardPileCmd.Add(card, PileType.Deck);
            if (!result.success)
            {
                // 遇到阻止入牌的遗物时，清除尚未入牌堆的副本，不让原主白白丢牌。
                if (card.Pile == null && Participant.RunState.ContainsCard(card)) Participant.RunState.RemoveCard(card);
                continue;
            }
            recipient._duplicate = claimants.Length > 1;
            recipient._received = result.cardAdded.Title;
            delivered++;
        }
        if (delivered > 0)
            await CardPileCmd.RemoveFromDeck(original, false);
        else
        {
            _returned = true;
            if (original.IsUpgradable) CardCmd.Upgrade(original, CardPreviewStyle.EventLayout);
        }
    }

    private string ResultLine()
    {
        var items = new List<string>();
        if (_tookGold)
        {
            var gold = L10NLookup($"{Id.Entry}.results.GOLD");
            gold.Add("Amount", _gold);
            items.Add(gold.GetFormattedText());
        }
        if (_received != null) items.Add(_received);
        if (_returned) items.Add(_deposit!.Title);
        var row = L10NLookup($"{Id.Entry}.results.ROW");
        row.Add("Name", Nickname);
        row.Add("Lost", _depositTitle ?? "—");
        row.Add("Got", items.Count == 0 ? "—" : string.Join(" + ", items));
        return row.GetFormattedText();
    }

    private void Finish(string summary)
    {
        string ending = _tookGold ? "GOLD" : _duplicate ? "COPIES" : _received != null ? "FOUND"
            : _returned ? "RETURN" : "PASS";
        var story = Page(ending);
        if (_duplicate)
        {
            int count = Party<GfLostProperty>().Count(e => e._claim == _claim);
            story.Add("Count", L10NLookup($"{Id.Entry}.results.COUNT_{count}"));
        }
        if (_tookGold && Party<GfLostProperty>().All(e => e._tookGold))
        {
            SetEventFinished(story);
            return;
        }
        var result = Page("RESULT");
        result.Add("Story", story);
        result.Add("Results", summary);
        if (!_duplicate)
        {
            SetEventFinished(result);
            return;
        }
        // 复制品已在统一结算时入包，收下只切换本人的页面，避免额外点击造成重复领牌。
        var accept = new EventOption(this, () =>
        {
            SetEventFinished(result);
            return Task.CompletedTask;
        }, $"{Id.Entry}.pages.COPIES.options.ACCEPT");
        accept.Description.Add("Card", _received!);
        _step = Step.Accepting;
        SetEventState(story, [accept]);
        PlayQueuedChoice();
    }
}

/// <summary>0.115 起原版会排队等待上一页操作，旧版在柜台就绪后再交还原版记录选项。</summary>
[HarmonyPatch(typeof(EventSynchronizer), "ChooseOptionForEvent")]
internal static class CounterChoiceOrder
{
    private static bool Prepare() => AccessTools.Method(typeof(EventSynchronizer), "ChooseOptionAfter") == null;
    private static readonly Action<EventSynchronizer, Player, int> Choose =
        AccessTools.Method(typeof(EventSynchronizer), "ChooseOptionForEvent")
            .CreateDelegate<Action<EventSynchronizer, Player, int>>();

    private static bool Prefix(EventSynchronizer __instance, Player player, int optionIndex) =>
        __instance.GetEventForPlayer(player) is not GfLostProperty counter ||
        !counter.QueueIfBusy(() => Choose(__instance, player, optionIndex));
}

/// <summary>领取金币后只让首次叙述淡入，柜台刷新和最终名单不能让这段文字重新从头播放。</summary>
[HarmonyPatch(typeof(NEventLayout), "AnimateIn")]
internal static class CounterKeepStory
{
    private static readonly AccessTools.FieldRef<NEventLayout, EventModel> Current =
        AccessTools.FieldRefAccess<NEventLayout, EventModel>("_event");

    private static bool Prefix(NEventLayout __instance) => Current(__instance) is not GfLostProperty { GoldShown: true };
}

/// <summary>原版锁定选项禁止点击也跳过了悬停。只给柜台的只读选项补上卡牌预览。</summary>
[HarmonyPatch(typeof(NEventOptionButton), "OnFocus")]
internal static class CounterHover
{
    internal const string WatchKey = "GF_LOST_PROPERTY.pages.COUNTER.options.WATCH";
    private static void Postfix(NEventOptionButton __instance)
    {
        if (__instance.Option.TextKey == WatchKey)
            NHoverTipSet.CreateAndShow(__instance, __instance.Option.HoverTips);
    }
}

[HarmonyPatch(typeof(NEventOptionButton), "OnUnfocus")]
internal static class CounterUnhover
{
    private static void Postfix(NEventOptionButton __instance)
    {
        if (__instance.Option.TextKey == CounterHover.WatchKey) NHoverTipSet.Remove(__instance);
    }
}
