// 在原版战斗流程中接入代行、回合末留锅、保险理赔以及功效图标。
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Orbs;
using MegaCrit.Sts2.Core.Runs;

namespace GoodFriend;

/// <summary>原版先等待球槽被动，再检查该玩家的手牌并处理虚无；在这个交界点判定「代行」。</summary>
[HarmonyPatch(typeof(CombatManager), "DoTurnEnd")]
[HarmonyPatch(MethodType.Async)]
internal static class KeyboardBeforeHandCleanup
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var beforeTurnEnd = AccessTools.Method(typeof(OrbQueue), nameof(OrbQueue.BeforeTurnEnd));
        var settle = AccessTools.Method(typeof(KeyboardBeforeHandCleanup), nameof(AfterOrbs));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(beforeTurnEnd))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = settle;
            }
            yield return instruction;
        }
    }

    private static async Task AfterOrbs(OrbQueue orbs, PlayerChoiceContext ctx)
    {
        var recipient = (ctx as HookPlayerChoiceContext)?.Owner;
        var state = recipient?.Creature.CombatState;
        await orbs.BeforeTurnEnd(ctx);
        if (recipient != null && state?.Players.Count > 1 && !CombatManager.Instance.IsOverOrEnding
            && ReferenceEquals(recipient.Creature.CombatState, state))
            await FriendCombat.For(state).SettleKeyboardHand(recipient);
    }
}

/// <summary>在原版目标判定通过后，检查《下回合一定还》的队友目标是否有可出借的能量。</summary>
[HarmonyPatch(typeof(CardModel), nameof(CardModel.IsValidTarget))]
internal static class BorrowTarget
{
    private static void Postfix(CardModel __instance, Creature? target, ref bool __result)
    {
        // 普通队友牌沿用原版 AnyAlly。借款在确认出牌前还要检查目标能否出借能量。
        if (__result && __instance is GfBorrow borrow) __result = borrow.GetTeammate(target) != null;
    }
}

/// <summary>玩家死亡后若已有待处理的保险理赔，保留其战斗牌堆供复活后使用。</summary>
[HarmonyPatch(typeof(CombatManager), nameof(CombatManager.RemoveDeadPlayerCardsFromCombat))]
internal static class KeepInsuredDeck
{
    private static bool Prefix(Player player, ref Task __result)
    {
        if (player.Creature.CombatState is not { } state || state.Players.Count < 2 || !FriendCombat.For(state).HasClaim(player))
            return true;
        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>从死亡清理的移牌批次中排除《锅》，让它在原牌堆等待玩家方回合末结算。</summary>
[HarmonyPatch(typeof(CombatManager), nameof(CombatManager.RemoveDeadPlayerCardsFromCombat))]
[HarmonyPatch(MethodType.Async)]
internal static class KeepPotUntilTurnEnd
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> codes)
    {
        var remove = AccessTools.Method(typeof(CardPileCmd), nameof(CardPileCmd.RemoveFromCombat),
            [typeof(IEnumerable<CardModel>), typeof(bool)]);
        var removeWithoutPot = AccessTools.Method(typeof(KeepPotUntilTurnEnd), nameof(RemoveWithoutPot));

        // 只筛选死亡清理已收集的牌，让《锅》留在原堆等待玩家方回合末结算。
        foreach (var code in codes)
        {
            if (code.Calls(remove)) code.operand = removeWithoutPot;
            yield return code;
        }
    }

    private static Task RemoveWithoutPot(IEnumerable<CardModel> cards, bool skipVisuals)
        => CardPileCmd.RemoveFromCombat(cards.Where(card => card is not GfPot), skipVisuals);
}

/// <summary>死亡指令判定团灭时检查待理赔记录，有可救援的玩家则暂缓判负。</summary>
[HarmonyPatch(typeof(CreatureCmd), nameof(CreatureCmd.Kill), typeof(IReadOnlyCollection<Creature>), typeof(CardModel), typeof(bool))]
[HarmonyPatch(MethodType.Async)]
internal static class InsuranceWipeCheck
{
    // 替换团灭判定，保留普通死亡和免死遗物的原版结算。
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> codes)
    {
        foreach (var code in codes)
        {
            if (code.operand is MethodInfo method && method.DeclaringType == typeof(Enumerable)
                && method.Name == nameof(Enumerable.All) && method.IsGenericMethod && method.GetGenericArguments()[0] == typeof(Player))
            {
                code.opcode = OpCodes.Call;
                code.operand = AccessTools.Method(typeof(InsuranceWipeCheck), nameof(AllForLoss));
            }
            yield return code;
        }
    }

    private static bool AllForLoss(IEnumerable<Player> players, Func<Player, bool> test)
    {
        if (!players.All(test)) return false;
        return !Covered(players.FirstOrDefault()?.Creature.CombatState);
    }

    internal static bool Covered(ICombatState? state)
        => state != null && state.Players.Count > 1 && CombatManager.Instance.IsInProgress && FriendCombat.For(state).RescuingWipe;
}

/// <summary>团灭后若有保险理赔可救援，暂缓将战局标记为结束。</summary>
[HarmonyPatch(typeof(RunState), nameof(RunState.IsGameOver), MethodType.Getter)]
internal static class PendingClaimRunResult
{
    private static void Postfix(RunState __instance, ref bool __result)
    {
        if (__result && InsuranceWipeCheck.Covered(__instance.Players.FirstOrDefault()?.Creature.CombatState)) __result = false;
    }
}

/// <summary>保险暂缓团灭时跳过敌人的招式，让原版回合交接推进到理赔时机。</summary>
[HarmonyPatch(typeof(MonsterModel), nameof(MonsterModel.PerformMove))]
internal static class SkipMovesOnCoveredWipe
{
    private static bool Prefix(MonsterModel __instance, ref Task __result)
    {
        if (!InsuranceWipeCheck.Covered(__instance.Creature.CombatState)) return true;
        // 原有战斗流程会完成一次同步的回合交接。
        __result = Task.CompletedTask;
        return false;
    }
}

/// <summary>为 GoodFriend 功效的常规图标和大图标解析模组内的资源路径。</summary>
[HarmonyPatch]
internal static class FriendPowerIcons
{
    private static IEnumerable<MethodBase> TargetMethods()
        => new[] { nameof(PowerModel.PackedIconPath), nameof(PowerModel.ResolvedBigIconPath) }
            .Select(n => AccessTools.PropertyGetter(typeof(PowerModel), n));

    private static bool Prefix(PowerModel __instance, ref string __result)
    {
        if (__instance is not FriendPower p) return true;
        __result = $"res://GoodFriend/icons/{p.Illustration}.png";
        return false;
    }
}
