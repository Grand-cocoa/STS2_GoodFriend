using MegaCrit.Sts2.Core.Entities.Powers;

namespace GoodFriend;

/// <summary>「俺也一样」按施加者与搭档配对。若双方本回合的首牌同型，在后一张牌结算后为仍存活的双方提供格挡。</summary>
public sealed class GfEchoPower : FriendPower
{
    internal override string Illustration => "GF_SAME_HERE";
    // 同一搭档身上按出牌者分开叠加；原版计数图标直接显示这一对的总格挡。
    public override PowerInstanceType InstanceType => PowerInstanceType.InstancedPerApplier;

    private EchoTurn<CardType> _turn;
    private CardPlay? _payAfter;

    public override Task BeforeSideTurnStart(PlayerChoiceContext ctx, CombatSide side,
        IReadOnlyList<Creature> participants, ICombatState state)
    {
        if (side == CombatSide.Player)
        {
            _turn.Begin();
            _payAfter = null;
        }
        return Task.CompletedTask;
    }

    public override Task BeforeCardPlayed(CardPlay play)
    {
        // 在牌开始打出时记首牌，避免牌的效果自动打出另一张牌时颠倒先后顺序。
        bool issuer = play.Player.Creature == Applier;
        if ((issuer || play.Player.Creature == Owner) && _turn.RecordFirst(issuer, play.Card.Type))
            _payAfter = play;
        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext ctx, CardPlay play)
    {
        if (_payAfter != play) return;
        _payAfter = null;
        if (Applier is not { IsAlive: true } issuer || !Owner.IsAlive) return;

        int block = Amount;
        await CreatureCmd.GainBlock(issuer, block, ValueProp.Unpowered, null);
        if (Owner.IsAlive) await CreatureCmd.GainBlock(Owner, block, ValueProp.Unpowered, null);
    }

    public override Task AfterDeath(PlayerChoiceContext ctx, Creature creature, CardModel? source, bool prevented, float anim)
        => !prevented && creature == Applier ? PowerCmd.Remove(this) : Task.CompletedTask;
}
