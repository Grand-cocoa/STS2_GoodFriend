using System.Runtime.CompilerServices;

namespace GoodFriend;

/// <summary>为每场联机战斗保存共享状态，并按引擎事件的结算顺序调用各张牌的规则。</summary>
public sealed partial class FriendCombat
{
    private static readonly ConditionalWeakTable<ICombatState, FriendCombat> Battles = new();
    private readonly ICombatState _combat;
    // 报点需要判断原牌是否仍在结算；锅的快照随同一次出牌登记、取回，嵌套出牌不会串用。
    private readonly List<(CardPlay Play, GfPot[] PotsBeforePlay)> _playing = [];
    private readonly Dictionary<Player, int> _nextDraw = [], _thisDraw = [];
    internal GfCombatHooks Listener { get; }

    private FriendCombat(ICombatState state)
    {
        _combat = state;
        Listener = GfCombatHooks.Create(this);
    }

    public static FriendCombat For(ICombatState state) => Battles.GetValue(state, s => new FriendCombat(s));

    internal void NextDraw(Player player, int delta) => _nextDraw[player] = _nextDraw.GetValueOrDefault(player) + delta;
    private static Task Shield(Player p, int n) => CreatureCmd.GainBlock(p.Creature, n, ValueProp.Unpowered, null);

    public Task BeforeCardPlayed(CardPlay play)
    {
        _playing.Add((play, SnapshotPots(play)));
        return Task.CompletedTask;
    }

    public async Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay play)
    {
        var card = play.Card;
        Player player = card.Owner;
        var active = _playing.LastOrDefault(item => item.Play == play);
        _playing.Remove(active);
        await OnKeyboardPlayed(ctx, card, play.Player);
        await SettleApplause(ctx, play, player);
        await PassPots(play.Player, active.PotsBeforePlay);
        await SettleCalloutsAfterCardPlayed(ctx, play);
    }

    internal void RecordHit(Creature? dealer, DamageResult result, ValueProp props, Creature target, CardModel? source)
    {
        Player? attacker = dealer?.Player ?? dealer?.PetOwner;
        if (attacker == null) return;
        RecordFocusFireHit(attacker, target, props, source);
        RecordAssist(attacker, result);
    }

    public async Task AfterDeath(Creature creature, bool wasRemovalPrevented)
    {
        if (creature.Side == CombatSide.Enemy)
            await SettleAssist(creature, wasRemovalPrevented);
        else
            await FileDeathClaim(creature, wasRemovalPrevented);
    }

    public async Task BeforeSideTurnStart(PlayerChoiceContext ctx, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState state)
    {
        if (side != CombatSide.Player) return;
        ExpireScrapLabels();
        await ResolveInsurance(ctx);
        ClearFocusFireHits();
        ClearEndTurnEnergy();
        PrepareTurnDraw(participants, state);
    }

    // 两份保单须按玩家逐人处理。已领取死亡理赔的玩家跳过该轮的保单到期结算。
    private async Task ResolveInsurance(PlayerChoiceContext ctx)
    {
        foreach (var player in _combat.Players)
        {
            if (await RedeemDeathPolicy(player) || !player.Creature.IsAlive) continue;
            await ExpireDeathPolicy(ctx, player);
            await ExpireWorkPolicy(player);
        }
    }

    private void PrepareTurnDraw(IReadOnlyList<Creature> participants, ICombatState state)
    {
        _thisDraw.Clear();
        foreach (var p in state.Players)
            if (participants.Contains(p.Creature) && _nextDraw.Remove(p, out int n)) _thisDraw[p] = n;
    }

    public decimal ModifyHandDraw(Player player, decimal count) => Math.Max(0, count + _thisDraw.GetValueOrDefault(player));

    public async Task BeforeSideTurnEndVeryEarly(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player) return;
        await SettleLights(ctx);
        await ExplodePots(ctx);
        await ExpireAssistMarks();
        await GfSavePotionPower.ExpireUnused(_combat);
    }

    public async Task AfterSideTurnEndLate(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player) return;
        await FinishKeyboardTurn();
        await SettleScrap();
    }
}
