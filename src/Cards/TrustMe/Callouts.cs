using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Localization;

namespace GoodFriend;

/// <summary>一层报点独占一个实例，绑定施加者以及出牌时确定的追加伤害。</summary>
public sealed class GfCalloutPower : FriendPower
{
    private const int NormalDamage = 9;
    private const int UpgradedDamage = 12;
    internal const int HealthCost = 3;
    private const string Bonus = "BonusDamage";

    internal override string Illustration => "GF_TRUST_ME";
    public override PowerType Type => PowerType.None;
    public override PowerInstanceType InstanceType => PowerInstanceType.Instanced;
    protected override IEnumerable<DynamicVar> CanonicalVars =>
        [new IntVar(Bonus, NormalDamage), new IntVar(nameof(HealthCost), HealthCost)];
    internal int BonusDamage => DynamicVars[Bonus].IntValue;
    internal bool Claimed { get; set; }

    /// <summary>卡牌悬停与实际施加使用同样的数值，但预览实例不会进入战斗。</summary>
    internal static GfCalloutPower Create(bool upgraded)
    {
        var mark = (GfCalloutPower)ModelDb.Power<GfCalloutPower>().ToMutable(0);
        mark.DynamicVars[Bonus].BaseValue = upgraded ? UpgradedDamage : NormalDamage;
        return mark;
    }

    public override LocString Description
    {
        get
        {
            var text = base.Description;
            DynamicVars.AddTo(text);
            return text;
        }
    }
}

/// <summary>处理「他大残，信我」的报点：攻击前记录已有标记，命中后追加伤害，再按目标最终是否存活向施加者收取代价。</summary>
public sealed partial class FriendCombat
{
    /// <summary>保存攻击开始时的一份报点及其目标和施加者，以便移除标记后仍可向原施加者结算代价。</summary>
    private sealed record Callout(Creature Target, Creature Issuer, GfCalloutPower Mark);
    private readonly ConditionalWeakTable<AttackCommand, Callout[]> _calloutsBeforeAttack = new();
    private readonly Dictionary<CardPlay, List<Callout>> _calloutsAwaitingCardEnd = [];

    /// <summary>每次攻击只会触发开打前已存在的报点，包括出牌者本人打出的下一击。</summary>
    public Task BeforeAttack(AttackCommand command)
    {
        var marks = _combat.Enemies.SelectMany(enemy => enemy.GetPowerInstances<GfCalloutPower>()
            .Where(mark => mark.Applier != null && !mark.Claimed)
            .Select(mark => new Callout(enemy, mark.Applier!, mark))).ToArray();
        if (marks.Length > 0) _calloutsBeforeAttack.Add(command, marks);
        return Task.CompletedTask;
    }

    public async Task AfterAttack(PlayerChoiceContext ctx, AttackCommand command)
    {
        if (!_calloutsBeforeAttack.TryGetValue(command, out var before)) return;
        _calloutsBeforeAttack.Remove(command);
        var hit = command.Results.SelectMany(segment => segment).Select(result => result.Receiver).ToHashSet();
        var triggered = before.Where(c => hit.Contains(c.Target) && c.Target.IsAlive
            && !c.Mark.Claimed && c.Target.Powers.Contains(c.Mark)).ToArray();
        if (triggered.Length == 0) return;

        // 在第一个异步回调前领走整批标记，嵌套攻击不会再次触发同一份。
        foreach (var c in triggered) c.Mark.Claimed = true;
        foreach (var c in triggered) await PowerCmd.Remove(c.Mark);
        foreach (var c in triggered)
            if (c.Target.IsAlive) await FriendCard.Hit(ctx, c.Target, c.Mark.BonusDamage);

        // 一张牌可能连续发起多次攻击。先等整张牌结算，再统一检查目标是否存活。
        if (command.CardPlay is { } play && _playing.Any(active => active.Play == play))
        {
            if (!_calloutsAwaitingCardEnd.TryGetValue(play, out var pending))
                _calloutsAwaitingCardEnd[play] = pending = [];
            pending.AddRange(triggered);
        }
        else await SettleCalloutCosts(ctx, triggered);
    }

    /// <summary>整张牌结算完毕后，再统一收取攻击过程中累积的报点代价。</summary>
    private Task SettleCalloutsAfterCardPlayed(PlayerChoiceContext ctx, CardPlay play) =>
        _calloutsAwaitingCardEnd.Remove(play, out var callouts) ? SettleCalloutCosts(ctx, callouts) : Task.CompletedTask;

    private static async Task SettleCalloutCosts(PlayerChoiceContext ctx, IEnumerable<Callout> callouts)
    {
        // 同一目标只取一次最终存活判定，之后每一份报点各向自己的施加者收取代价。
        var costs = callouts.Where(c => c.Target.IsAlive).ToArray();
        foreach (var c in costs)
            if (c.Issuer.IsAlive) await FriendCard.Hit(ctx, c.Issuer, GfCalloutPower.HealthCost, bypassBlock: true);
    }
}
