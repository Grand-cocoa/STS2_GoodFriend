using System.Reflection.Emit;
using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;

namespace GoodFriend;

/// <summary>仅在多人房间生成时扩充待洗牌列表，单人局的随机序列不受影响。</summary>
[HarmonyPatch(typeof(ActModel), nameof(ActModel.GenerateRooms), typeof(Rng), typeof(UnlockState), typeof(bool), typeof(bool))]
internal static class FriendEventPool
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var shared = AccessTools.PropertyGetter(typeof(ModelDb), nameof(ModelDb.AllSharedEvents));
        return new CodeMatcher(instructions).MatchStartForward(CodeMatch.Calls(shared))
            .ThrowIfInvalid("未找到原版共享事件池。").Advance(1)
            .Insert(CodeInstruction.LoadArgument(3), CodeInstruction.Call(typeof(FriendEventPool), nameof(IncludeFriends)))
            .InstructionEnumeration();
    }

    internal static IEnumerable<EventModel> IncludeFriends(IEnumerable<EventModel> events, bool multiplayer) =>
        multiplayer ? events.Append(ModelDb.Event<GfGroupPhoto>()).Append(ModelDb.Event<GfLastSip>())
            .Append(ModelDb.Event<GfLostProperty>()) : events;
}

/// <summary>事件图鉴和控制台从完整目录查找模型，房间抽取仍单独按联机人数筛选。</summary>
[HarmonyPatch(typeof(ModelDb), nameof(ModelDb.AllEvents), MethodType.Getter)]
internal static class FriendEventCatalog
{
    private static void Postfix(ref IEnumerable<EventModel> __result) =>
        __result = FriendEventPool.IncludeFriends(__result, true);
}

/// <summary>原版为每名玩家创建独立事件副本。只从本房间读取队员和选项，不在全局保留事件进度。</summary>
public abstract class FriendEvent : EventModel
{
    protected Player Participant => Owner!;
    protected string Nickname => NameOf(Participant);
    protected static string NameOf(Player player) =>
        PlatformUtil.GetPlayerName(RunManager.Instance.NetService.Platform, player.NetId);

    public override bool IsAllowed(IRunState runState) => runState.Players.Count > 1;

    protected LocString Page(string page) => L10NLookup($"{Id.Entry}.pages.{page}.description");

    protected EventOption Waiting(string page) => new(this, null, $"{Id.Entry}.pages.{page}.options.WAIT");
}

/// <summary>非投票事件使用游戏同步的个人选项。连接中断时补齐空位，避免其他人一直等待。</summary>
public abstract class IndividualFriendEvent : FriendEvent
{
    private RunLobby? _lobby;

    // 0.114 和 0.115 的 Events 返回类型不同。逐个按座次取副本在两个版本中均可用。
    protected T[] Party<T>() where T : IndividualFriendEvent =>
        Participant.RunState.Players.Select(RunManager.Instance.EventSynchronizer.GetEventForPlayer)
            .OfType<T>().ToArray();

    public override async Task AfterEventStarted()
    {
        await base.AfterEventStarted();
        _lobby = RunManager.Instance.RunLobby;
        if (_lobby == null) return;
        _lobby.RemotePlayerDisconnected += PeerLeft;
        foreach (var player in Participant.RunState.Players.Where(p => !_lobby.PlayerIds.Contains(p.NetId)))
            await SkipAbsent(player.NetId);
    }

    private void PeerLeft(ulong id) => TaskHelper.RunSafely(SkipAbsent(id));
    protected abstract Task SkipAbsent(ulong id);

    protected override void OnEventFinished()
    {
        if (_lobby != null) _lobby.RemotePlayerDisconnected -= PeerLeft;
        base.OnEventFinished();
    }
}
