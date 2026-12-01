using System.Runtime.CompilerServices;

namespace GoodFriend;

// One listener per combat. All clients process the same ordered engine events and choice results.
public sealed partial class FriendCombat
{
    private static readonly ConditionalWeakTable<ICombatState, FriendCombat> Battles = new();
    private readonly ICombatState _combat;
    internal GfCombatHooks Listener { get; }
    private FriendCombat(ICombatState state)
    {
        _combat = state;
        Listener = GfCombatHooks.Create(this);
    }
    public static FriendCombat For(ICombatState state) => Battles.GetValue(state, s => new FriendCombat(s));

    internal sealed record Applause(Player Owner, bool Upgraded)
    {
        internal int LastRound = -1;
    }
    internal readonly HashSet<Player> PaidWorkers = [];
    internal readonly List<Applause> ApplauseCards = [];
    // 读取现有战斗记录，悬停和绘制角标不会创建战斗监听器。
    internal static IEnumerable<Applause> ApplauseFor(ICombatState state, Player? owner) =>
        Battles.TryGetValue(state, out var battle) ? battle.ApplauseCards.Where(a => a.Owner == owner) : [];
    internal readonly Dictionary<Player, int> FinalEnergy = [];
    private readonly Dictionary<Creature, HashSet<Player>> _hits = [];
    private readonly Dictionary<Creature, (Player Killer, Player[] Assistants)> _pendingAssists = [];
    private readonly List<(CardPlay Play, GfPot[] PotsBeforePlay)> _playing = [];
    private readonly Dictionary<Player, int> _nextEnergy = [], _nextDraw = [], _thisDraw = [];

    internal void NextEnergy(Player player, int delta) => _nextEnergy[player] = _nextEnergy.GetValueOrDefault(player) + delta;
    internal void NextDraw(Player player, int delta) => _nextDraw[player] = _nextDraw.GetValueOrDefault(player) + delta;
    internal bool HitByAnother(Player player, Creature target)
        => _hits.TryGetValue(target, out var hitters) && hitters.Any(p => p != player);
    private static Task Shield(Player p, int n) => CreatureCmd.GainBlock(p.Creature, n, ValueProp.Unpowered, null);

    public Task BeforeCardPlayed(CardPlay play)
    {
        // 只抓取玩家本次亲自出牌前就有的锅，开锅本身、自动打出和额外重复不多传一次。
        var pots = HotPotRules.IsManualPlay(play.IsAutoPlay, play.IsFirstInSeries)
            ? OwnedPots(play.Player).OrderBy(NetCombatCardDb.Instance.GetCardId).ToArray()
            : [];
        _playing.Add((play, pots));
        return Task.CompletedTask;
    }

    internal void RecordHit(Creature? dealer, DamageResult result, ValueProp props, Creature target, CardModel? source)
    {
        Player? attacker = dealer?.Player ?? dealer?.PetOwner;
        if (attacker == null) return;
        if (target.Side == CombatSide.Enemy && source?.Type == CardType.Attack && props.HasFlag(ValueProp.Move))
        {
            if (!_hits.TryGetValue(target, out var hitters)) _hits[target] = hitters = [];
            hitters.Add(attacker);
        }
        if (!result.WasTargetKilled || result.Receiver.Side != CombatSide.Enemy) return;
        // 按实际承伤者读取可见标记；保留重复出牌者，死亡确认后逐份支付。
        var assistants = result.Receiver.GetPowerInstances<GfAssistPower>()
            .Select(mark => mark.Applier?.Player).OfType<Player>()
            .Where(player => player != attacker).ToArray();
        if (assistants.Length > 0) _pendingAssists[result.Receiver] = (attacker, assistants);
    }

    private async Task SettleAssist(Creature target, bool prevented)
    {
        if (!_pendingAssists.Remove(target, out var claim) || prevented) return;
        foreach (var assistant in claim.Assistants)
        {
            await PlayerCmd.GainGold(GfAssistPower.AssistantGold, assistant);
            await PlayerCmd.GainGold(GfAssistPower.KillerGold, claim.Killer);
        }
    }

    public async Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay play)
    {
        var card = play.Card;
        Player player = card.Owner;
        var active = _playing.LastOrDefault(item => item.Play == play);
        _playing.Remove(active);
        await OnKeyboardPlayed(ctx, card, play.Player);
        if (play.IsFirstInSeries && play.Resources.EnergySpent >= 2)
        {
            foreach (var perk in ApplauseCards.Where(a => a.Owner != player && a.Owner.Creature.IsAlive
                         && a.LastRound != _combat.RoundNumber).ToArray())
            {
                perk.LastRound = _combat.RoundNumber;
                perk.Owner.Creature.GetPower<GfApplausePower>()?.RefreshIndicator();
                await CardPileCmd.Draw(ctx, perk.Owner);
                if (perk.Upgraded) await Shield(player, GfApplausePower.BonusBlock);
            }
        }
        if (active.PotsBeforePlay != null) await PassPots(play.Player, active.PotsBeforePlay);
        if (_calloutsAwaitingCardEnd.Remove(play, out var callouts)) await SettleCalloutCosts(ctx, callouts);
    }

    public async Task BeforeSideTurnStart(PlayerChoiceContext ctx, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState state)
    {
        if (side != CombatSide.Player) return;
        if (_scrap.ExpireLabels()) RefreshScrapCards();
        await ResolveInsurance(ctx);
        _hits.Clear();
        FinalEnergy.Clear();
        _thisDraw.Clear();
        foreach (var p in state.Players)
            if (participants.Contains(p.Creature) && _nextDraw.Remove(p, out int n)) _thisDraw[p] = n;
    }

    public decimal ModifyHandDraw(Player player, decimal count) => Math.Max(0, count + _thisDraw.GetValueOrDefault(player));

    public async Task AfterEnergyReset(Player player)
    {
        if (!_nextEnergy.Remove(player, out int amount)) return;
        if (amount > 0) await PlayerCmd.GainEnergy(amount, player);
        if (amount < 0) await PlayerCmd.LoseEnergy(-amount, player);
    }

    public async Task BeforeSideTurnEndVeryEarly(PlayerChoiceContext ctx, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player) return;
        await SettleLights(ctx);
        await ExplodePots(ctx);
        // 沿用玩家方回合末的到期时点，同时移除血条图标及其对应的赏金资格。
        var marks = _combat.Enemies.SelectMany(enemy => enemy.GetPowerInstances<GfAssistPower>()).ToArray();
        foreach (var mark in marks) await PowerCmd.Remove(mark);
        // 与原先的用药期限一致，玩家方回合末结算后收回所有未触发的提示。
        var unused = _combat.Players.SelectMany(p => p.Creature.GetPowerInstances<GfSavePotionPower>()).ToArray();
        foreach (var effect in unused)
            if (effect.Owner?.Powers.Contains(effect) == true) await PowerCmd.Remove(effect);
    }
}
