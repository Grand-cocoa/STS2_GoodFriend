using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.HoverTips;

namespace GoodFriend;

/// <summary>每名玩家各持有自己的寄存单。认领以队伍座次为准，同名卡牌也能精确追溯到原主。</summary>
public sealed class GfLostProperty : IndividualFriendEvent
{
    // 争抢藏宝图的结局会同时展示给认领人和未取得其他物品的原主。
    private const string DestroyedMapPage = "MAP_DESTROYED";

    private enum Step { Choosing, SelectingCard, Deposited, Watching, Claiming, Submitted, Absent, Settling }
    private Step _step;
    private CardModel? _deposit;
    private string? _depositTitle;
    private GfLostProperty? _claim;
    private bool _tookGold;
    private int _gold;
    private string? _received;
    private bool _returned;
    private bool _duplicate;
    private bool _mapDestroyed;
    private TaskCompletionSource? _counterReady;
    private CancellationTokenSource? _selection;
    private Action? _nextChoice;
    internal bool GoldShown { get; private set; }

    protected override IReadOnlyList<EventOption> GenerateInitialOptions()
    {
        var cards = Participant.Deck.Cards;
        // 沿用原版可移除限制，避免通过柜台丢掉永恒牌。
        bool canDrop = cards.Any(c => c.IsRemovable);
        // 交牌前先让持图者知道风险，双人局最多只有一名认领人。
        bool mapAtRisk = Participant.RunState.Players.Count > 2 && cards.Any(c => c is SpoilsMap && c.IsRemovable);
        var drop = new EventOption(this, canDrop ? Deposit : null, InitialOptionKey(mapAtRisk ? "DROP_WITH_MAP" : "DROP"));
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
        string action = watch ? "WATCH" : card is SpoilsMap ? "CLAIM_MAP" : "CLAIM";
        string key = $"{Id.Entry}.pages.COUNTER.options.{action}";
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

    // 旧版只需暂存柜台开放前抵达的认领。认领提交后只剩原版离开按钮，不再等待下一页选择。
    internal bool QueueIfBusy(Action choose)
    {
        if (_step is Step.Submitted or Step.Settling) return true;
        if (_step is not (Step.SelectingCard or Step.Deposited)) return false;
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
            // 按原主座次逐件结算。认领别人的物品不影响自己交出的牌是否退回。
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
        var action = FriendRules.ResolveLostItem(original is SpoilsMap, claimants.Length);
        if (action == LostItemAction.Destroy)
        {
            // 原版移牌会同时注销这张图的藏宝标记。不要生成副本，否则读档后会再次登记任务。
            await CardPileCmd.RemoveFromDeck(original, false);
            _mapDestroyed = true;
            return;
        }

        var run = Participant.RunState;
        var snapshot = original is SpoilsMap ? null : original.ToSerializable();
        int delivered = 0;
        foreach (var recipient in claimants)
        {
            CardModel card;
            if (snapshot == null)
            {
                // 藏宝坐标不随卡牌存档保存。沿用运行时坐标，新图入牌时由原版登记任务，
                // 确认成功后再移除原件，入牌失败则原主仍持有有效的藏宝图。
                card = run.CloneCard(original);
                card.GiveToAnotherPlayer(recipient.Participant);
            }
            else
            {
                // 普通牌逐份从原件还原，保留附魔、合照标签和升级等级。
                card = run.LoadCard(snapshot, recipient.Participant);
            }
            if (card.IsUpgradable) CardCmd.Upgrade(card, CardPreviewStyle.None);
            if (action == LostItemAction.Copy) EventCardMarks.MarkDuplicate(card);
            var result = await CardPileCmd.Add(card, PileType.Deck);
            if (!result.success)
            {
                // 遇到阻止入牌的遗物时，清除尚未入牌堆的副本，不让原主白白丢牌。
                if (card.Pile == null && run.ContainsCard(card)) run.RemoveCard(card);
                continue;
            }
            recipient._duplicate = action == LostItemAction.Copy;
            recipient._received = ResultTitle(result.cardAdded);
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

    // 以实际入包或退回的牌为准，名字相同时也能区分老旧复制品和普通原牌。
    private string ResultTitle(CardModel card)
    {
        if (!EventCardMarks.IsAged(card)) return card.Title;
        var title = L10NLookup($"{Id.Entry}.results.AGED_CARD");
        title.Add("Card", card.Title);
        title.Add("Tag", EventCardMarks.AgedLabel);
        return title.GetFormattedText();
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
        if (_returned) items.Add(ResultTitle(_deposit!));
        var row = L10NLookup($"{Id.Entry}.results.ROW");
        row.Add("Name", Nickname);
        row.Add("Lost", _mapDestroyed
            ? L10NLookup($"{Id.Entry}.results.DESTROYED_MAP").GetFormattedText()
            : _depositTitle ?? "—");
        row.Add("Got", items.Count == 0 ? "—" : string.Join(" + ", items));
        return row.GetFormattedText();
    }

    private void Finish(string summary)
    {
        // 藏宝图被销毁时，原主若另有所得，仍展示那份奖励的结局。
        string ending = this switch
        {
            { _tookGold: true } => "GOLD",
            { _duplicate: true } => "COPIES",
            { _received: not null } => "FOUND",
            { _mapDestroyed: true } or { _claim._mapDestroyed: true } => DestroyedMapPage,
            { _returned: true } => "RETURN",
            _ => "PASS"
        };
        var story = Page(ending);
        if (_duplicate || ending == DestroyedMapPage)
        {
            // 原主可能放弃了认领，此时应统计认领其藏宝图的人数，不能统计放弃人数。
            var offer = ending == DestroyedMapPage && _mapDestroyed ? this : _claim;
            int count = Party<GfLostProperty>().Count(e => e._claim == offer);
            story.Add("Count", L10NLookup($"{Id.Entry}.results.COUNT_{count}"));
        }
        // 奖励已统一结算。所有人直接看到个人结局和同一份名单，由原版提供「离开」按钮。
        var result = Page("RESULT");
        result.Add("Story", story);
        result.Add("Results", summary);
        SetEventFinished(result);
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
