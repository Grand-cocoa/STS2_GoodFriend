using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Powers;

namespace GoodFriend;

/// <summary>每次出牌留下一份待结算状态，保留原出牌上下文供回合末的格挡修正使用。</summary>
public sealed class GfLightsOutPower : FriendPower
{
    private CardPlay? _play;
    private decimal _soloBlock = GfLightsOut.SoloBlock;
    private decimal _groupBlock = GfLightsOut.GroupBlock;
    private int _vulnerable = GfLightsOut.VulnerableAmount;
    internal override string Illustration => "GF_LIGHTS_OUT";
    public override PowerInstanceType InstanceType => PowerInstanceType.Instanced;
    public override PowerStackType StackType => PowerStackType.Single;
    // 已经打出的全队保护延续到玩家方回合末，即使出牌者在此之前倒下。
    public override bool ShouldPowerBeRemovedAfterOwnerDeath() => false;

    internal static Task Apply(PlayerChoiceContext ctx, CardPlay play)
    {
        var effect = (GfLightsOutPower)ModelDb.Power<GfLightsOutPower>().ToMutable(0);
        effect._play = play;
        effect._soloBlock = play.Card.DynamicVars.Block.BaseValue;
        effect._groupBlock = play.Card.DynamicVars[GfLightsOut.SharedBlock].BaseValue;
        effect._vulnerable = play.Card.DynamicVars[nameof(GfLightsOut.VulnerableAmount)].IntValue;
        return PowerCmd.Apply(ctx, effect, play.Player.Creature, 1, play.Player.Creature, play.Card);
    }

    /// <summary>回合内若原牌已经换主或移出战斗，格挡仍使用当时出牌者的敏捷。</summary>
    private CardPlay? SourcePlay()
    {
        var play = _play;
        if (play == null || play.Card.Owner == play.Player) return play;
        var source = (CardModel)play.Card.MutableClone();
        // 原版允许从可变副本解绑原持有人，再绑定给实际打出这张牌的玩家。
        source.Owner = null!;
        source.Owner = play.Player;
        return new CardPlay
        {
            Card = source, Player = play.Player, Target = play.Target, ResultPile = play.ResultPile,
            Resources = play.Resources, IsAutoPlay = play.IsAutoPlay, PlayIndex = play.PlayIndex, PlayCount = play.PlayCount
        };
    }

    public override LocString Description
    {
        get
        {
            var text = base.Description;
            var state = IsMutable ? Owner?.CombatState : null;
            var viewer = state?.Players.FirstOrDefault(LocalContext.IsMe)?.Creature ?? (IsMutable ? Owner : null);
            var cardSource = SourcePlay()?.Card;
            // 每个接收者的脆弱可能不同，悬停显示观看者自己的预计格挡。预览不消耗出牌次数类效果。
            int Preview(decimal amount) => state != null && viewer != null
                ? (int)Hook.ModifyBlock(state, viewer, amount, ValueProp.Move, cardSource, null, out _)
                : (int)amount;
            text.Add("SoloBlock", Preview(_soloBlock));
            text.Add("SharedBlock", Preview(_groupBlock));
            text.Add(nameof(GfLightsOut.VulnerableAmount), _vulnerable);
            return text;
        }
    }

    internal async Task Resolve(PlayerChoiceContext ctx, int savers, Player[] living)
    {
        var caster = Owner;
        var play = SourcePlay();
        await PowerCmd.Remove(this);
        if (savers == 0)
        {
            if (caster.IsAlive)
                await PowerCmd.Apply<VulnerablePower>(ctx, caster, _vulnerable, caster, play?.Card);
            return;
        }

        var amount = savers == 1 ? _soloBlock : _groupBlock;
        foreach (var player in living)
            await CreatureCmd.GainBlock(player.Creature, amount, ValueProp.Move, play);
    }
}

/// <summary>为「留个人关灯」记录每名玩家确认结束回合时的剩余能量，撤销时清除记录。玩家方回合末按存活者中留有能量的人数统一结算。</summary>
public sealed partial class FriendCombat
{
    private readonly Dictionary<Player, int> _endTurnEnergy = [];

    // 原版在玩家确认结束时通知一次。即使这次结束不可撤销，也要记下当时剩余的能量。
    internal static void RecordEndTurnEnergy(Player player, bool _)
    {
        if (player.Creature.CombatState is { Players.Count: > 1 } state)
            For(state)._endTurnEnergy[player] = player.PlayerCombatState?.Energy ?? 0;
    }

    // 成功撤销后作废这次记录，下次确认时重新读取能量。
    internal static void ForgetEndTurnEnergy(Player player)
    {
        if (player.Creature.CombatState is { } state && Battles.TryGetValue(state, out var battle))
            battle._endTurnEnergy.Remove(player);
    }

    /// <summary>新一轮玩家回合开始时，清除上一回合记录的剩余能量。</summary>
    private void ClearEndTurnEnergy() => _endTurnEnergy.Clear();

    private async Task SettleLights(PlayerChoiceContext ctx)
    {
        var players = _combat.Players.OrderBy(p => p.NetId).ToArray();
        var effects = players.SelectMany(p => p.Creature.GetPowerInstances<GfLightsOutPower>()).ToArray();
        if (effects.Length == 0) return;

        var living = players.Where(p => p.Creature.IsAlive).ToArray();
        // 先固定留费人数；同一回合的所有关灯状态都使用各玩家最后一次确认结束时的记录。
        int savers = living.Count(p => _endTurnEnergy.GetValueOrDefault(p, p.PlayerCombatState?.Energy ?? 0) > 0);
        foreach (var effect in effects)
            if (effect.Owner?.Powers.Contains(effect) == true) await effect.Resolve(ctx, savers, living);
    }
}
