using System.Reflection.Emit;
using HarmonyLib;

namespace GoodFriend;

/// <summary>预览与实战共用原版扣盾入口，在转移伤害之后、扣除格挡之前计算这张牌的破盾加成。</summary>
[HarmonyPatch(typeof(CreatureCmd), "GetDamageResults")]
internal static class ShieldDamagePatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        // 原版调用顺序为格挡持有者、剩余伤害、伤害属性、预演标志；保留原版破盾和扣血事件。
        var matcher = new CodeMatcher(instructions).MatchStartForward(
            CodeMatch.IsLdloc(), CodeMatch.IsLdarg(4), new CodeMatch(OpCodes.Ldc_I4_1),
            CodeMatch.Calls(AccessTools.Method(typeof(Creature), "DamageBlockInternal")))
            .ThrowIfInvalid("未找到原版扣盾调用，无法应用《盾给我留着》的破盾加成。");
        int damageLocal = matcher.Instruction.LocalIndex();
        return matcher.Insert(
            new CodeInstruction(OpCodes.Dup),
            CodeInstruction.LoadLocal(damageLocal, useAddress: true),
            CodeInstruction.LoadArgument(4),
            CodeInstruction.LoadArgument(6),
            CodeInstruction.Call(typeof(ShieldDamagePatch), nameof(AdjustDamage))
        ).InstructionEnumeration();
    }

    // 此时力量、虚弱等修正已经结算；无视格挡的攻击沿用原始伤害。
    private static void AdjustDamage(Creature receiver, ref decimal damage, ValueProp props, CardModel? cardSource)
    {
        if (cardSource is GfSaveShield && !props.HasFlag(ValueProp.Unblockable))
            damage = ShieldDamage.AgainstBlock(damage, receiver.Block);
    }
}
