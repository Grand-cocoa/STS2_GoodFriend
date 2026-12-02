// 将《下回合一定还》的能量债务接入原版功效的层数、结算和提示。
using HarmonyLib;
using MegaCrit.Sts2.Core.Models.Powers;

namespace GoodFriend;

/// <summary>保留原版「下回合能量」的欠款层数。正负相抵为零时仍由原版移除。</summary>
[HarmonyPatch(typeof(PowerModel), nameof(PowerModel.ShouldRemoveDueToAmount))]
internal static class KeepNextTurnEnergyDebt
{
    private static void Postfix(PowerModel __instance, ref bool __result)
    {
        if (__instance is EnergyNextTurnPower && __instance.Amount < 0) __result = false;
    }
}

/// <summary>原版加能量命令会忽略负数。欠款在持有者能量重置后走扣能量命令并结清。</summary>
[HarmonyPatch(typeof(EnergyNextTurnPower), nameof(EnergyNextTurnPower.AfterEnergyReset))]
internal static class RepayNextTurnEnergyDebt
{
    private static bool Prefix(EnergyNextTurnPower __instance, Player player, ref Task __result)
    {
        if (__instance.Amount >= 0 || __instance.Owner.Player != player) return true;
        __result = Repay(__instance, player);
        return false;
    }

    private static async Task Repay(EnergyNextTurnPower power, Player player)
    {
        await PlayerCmd.LoseEnergy(-power.Amount, player);
        await PowerCmd.Remove(power);
    }
}

/// <summary>沿用原版图标和名称，让负层数的悬停文字直接说明将扣除的能量。</summary>
[HarmonyPatch(typeof(PowerModel), "SmartDescriptionLocKey", MethodType.Getter)]
internal static class NextTurnEnergyDebtDescription
{
    private static void Postfix(PowerModel __instance, ref string __result)
    {
        if (__instance is EnergyNextTurnPower && __instance.IsMutable && __instance.Amount < 0)
            __result = "GF_BORROW_ENERGY_DEBT.smartDescription";
    }
}
