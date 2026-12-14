using System.Reflection.Emit;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Enchantments;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.HoverTips;

namespace GoodFriend;

/// <summary>拾取时只做一次选牌。遗物和附魔牌共用原版附魔提示链，避免重复插入状态。</summary>
public sealed class GfChalk : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Common;
    public override bool HasUponPickupEffect => true;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromEnchantment<GfInsight>();

    public override async Task AfterObtained()
    {
        var prefs = new CardSelectorPrefs(CardSelectorPrefs.EnchantSelectionPrompt, 1);
        var cards = await CardSelectCmd.FromDeckForEnchantment(Owner, ModelDb.Enchantment<GfInsight>(), 1, prefs);
        foreach (var card in cards)
        {
            CardCmd.Enchant<GfInsight>(card, 1);
            CardCmd.Preview(card);
        }
    }
}

/// <summary>附魔随战斗牌的副本重置。按实际命中的顺序寻找首个完全挡下正伤害的敌人。</summary>
public sealed class GfInsight : EnchantmentModel
{
    public override bool CanEnchantCardType(CardType cardType) => cardType == CardType.Attack;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<GfWeakSpotPower>()];

    public override async Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
    {
        if (Status != EnchantmentStatus.Normal || command.ModelSource != Card) return;
        // 等整次攻击结束再挂标记，避免同一次多段攻击的下一段提前把标记用掉。
        var hit = command.Results.SelectMany(hits => hits).FirstOrDefault(result =>
            result.Receiver.Side == CombatSide.Enemy && result.WasFullyBlocked && result.BlockedDamage > 0);
        if (hit == null) return;
        Status = EnchantmentStatus.Disabled;
        if (hit.Receiver.IsAlive && !hit.Receiver.HasPower<GfWeakSpotPower>())
            await PowerCmd.Apply<GfWeakSpotPower>(choiceContext, hit.Receiver, 1, command.Attacker, Card);
    }
}

/// <summary>敌方只保留一个破绽，任意玩家的下一次攻击都能利用它。</summary>
public sealed class GfWeakSpotPower : FriendPower
{
    internal override string Illustration => "GF_WEAK_SPOT";
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Single;
}

/// <summary>在随机目标已经抽出、原版尚未计算格挡的唯一攻击伤害入口消费标记。</summary>
[HarmonyPatch(typeof(AttackCommand), "ExecuteInternal", MethodType.Async)]
internal static class WeakSpotAttack
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var damage = AccessTools.Method(typeof(CreatureCmd), nameof(CreatureCmd.Damage),
            [typeof(PlayerChoiceContext), typeof(IEnumerable<DamageTargetData>), typeof(decimal), typeof(ValueProp),
                typeof(Creature), typeof(CardModel), typeof(CardPlay), typeof(ModifyDamageHookType)]);
        var replacement = AccessTools.Method(typeof(WeakSpotAttack), nameof(ResolveDamage));
        return new CodeMatcher(instructions).MatchStartForward(CodeMatch.Calls(damage))
            .ThrowIfInvalid("找不到原版攻击结算入口，无法应用弱点锁定。")
            .SetOperandAndAdvance(replacement).InstructionEnumeration();
    }

    private static async Task<IEnumerable<DamageResult>> ResolveDamage(PlayerChoiceContext context,
        IEnumerable<DamageTargetData> targets, decimal damage, ValueProp props, Creature? dealer,
        CardModel? source, CardPlay? play, ModifyDamageHookType modifiers)
    {
        var hits = targets as IReadOnlyList<DamageTargetData> ?? targets.ToArray();
        foreach (var hit in hits)
        {
            if (hit.target.GetPower<GfWeakSpotPower>() is not { } mark) continue;
            // 破盾可能再引起攻击，先移除标记，格挡已经耗尽时也只触发一次。
            await PowerCmd.Remove(mark);
            if (hit.target.Block > 0)
                await CreatureCmd.LoseBlock(context, hit.target, hit.target.Block, dealer);
        }
        return await CreatureCmd.Damage(context, hits, damage, props, dealer, source, play, modifiers);
    }
}
