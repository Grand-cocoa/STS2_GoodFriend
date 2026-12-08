using MegaCrit.Sts2.Core.Entities.Powers;

namespace GoodFriend;

/// <summary>每次出牌都在收盾队友身上留下一份用药奖励，分别保存施加者和抽牌张数。</summary>
public sealed class GfSavePotionPower : FriendPower
{
    private bool _claimed;
    internal override string Illustration => "GF_SAVE_POTION";
    public override PowerInstanceType InstanceType => PowerInstanceType.Instanced;
    public override PowerStackType StackType => PowerStackType.Single;

    /// <summary>玩家方回合末收回仍未触发的用药提示。</summary>
    internal static async Task ExpireUnused(ICombatState state)
    {
        var unused = state.Players.SelectMany(p => p.Creature.GetPowerInstances<GfSavePotionPower>()).ToArray();
        foreach (var effect in unused)
            if (effect.Owner?.Powers.Contains(effect) == true) await PowerCmd.Remove(effect);
    }

    internal static async Task OnPotionUsed(Player drinker)
    {
        var effects = drinker.Creature.GetPowerInstances<GfSavePotionPower>()
            .Where(effect => !effect._claimed)
            .Select(effect => (Mark: effect, Issuer: effect.Applier?.Player, Cards: effect.Amount)).ToArray();
        if (effects.Length == 0) return;

        // 这瓶药一次性触发已有的每一份奖励，抽牌或移除状态引起的后续事件不能重复领取。
        foreach (var effect in effects) effect.Mark._claimed = true;
        var ctx = new BlockingPlayerChoiceContext();
        foreach (var effect in effects)
        {
            if (drinker.Creature.Powers.Contains(effect.Mark)) await PowerCmd.Remove(effect.Mark);
            if (effect.Issuer is { } issuer && issuer.Creature.IsAlive) await CardPileCmd.Draw(ctx, effect.Cards, issuer);
            if (drinker.Creature.IsAlive) await CardPileCmd.Draw(ctx, effect.Cards, drinker);
        }
    }
}
