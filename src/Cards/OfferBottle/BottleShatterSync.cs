using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;

namespace GoodFriend;

/// <summary>参与者播完碎瓶后通知主机，由主机统一放行这一次的伤害结算。</summary>
internal static class BottleShatterSync
{
    private static Session? _current;

    internal static void OnCombatSetUp(CombatState state)
    {
        if (ReferenceEquals(_current?.State, state)) return;
        Close();
        var run = RunManager.Instance;
        if (run.NetService?.Type is NetGameType.Host or NetGameType.Client && run.RunLobby != null)
            _current = new Session(state, run.NetService, run.RunLobby);
    }

    internal static void OnCombatEnded(CombatRoom room)
    {
        if (ReferenceEquals(_current?.State, room.CombatState)) Close();
    }

    /// <summary>解除本场网络订阅，并唤醒所有仍在等动画的卡牌。</summary>
    internal static void Close()
    {
        var previous = _current;
        _current = null;
        previous?.Dispose();
    }

    /// <summary>读取原版即将分配给出牌者的选择编号，用它区分连续打出的同名牌。</summary>
    internal static uint NextChoiceId(Player owner)
    {
        var run = RunManager.Instance;
        var ids = run.PlayerChoiceSynchronizer?.ChoiceIds;
        int slot = owner.RunState.GetPlayerSlotIndex(owner);
        uint id = ids != null && (uint)slot < (uint)ids.Count ? ids[slot] : 0;
        // 从第一次选择开始记录本次动作中途离开的玩家，重连无需补播旧动画。
        if (_current is { } session && ReferenceEquals(session.State, owner.Creature.CombatState))
            session.Get(owner.NetId, id);
        return id;
    }

    /// <summary>只有出牌者和目标在本机播放。旁观者同样等待放行，回放直接重算牌效。</summary>
    internal static async Task<bool> WaitForPlayers(Player owner, Player friend, uint choiceId, Func<Task> showLocal)
    {
        var net = RunManager.Instance.NetService;
        if (net?.Type == NetGameType.Replay) return true;
        bool participant = LocalContext.IsMe(owner) || LocalContext.IsMe(friend);
        if (net?.Type is not (NetGameType.Host or NetGameType.Client))
        {
            if (participant && TestMode.IsOff) await PlayVisual(showLocal);
            return owner.Creature.CombatState != null;
        }

        var session = _current;
        if (session == null || !ReferenceEquals(session.State, owner.Creature.CombatState)) return false;
        var gate = session.Get(owner.NetId, choiceId);
        if (!gate.Friend.HasValue)
        {
            gate.Friend = friend.NetId;
            session.TryRelease(owner.NetId, choiceId, gate);
            if (participant && !gate.Completion.Task.IsCompleted)
                _ = session.PlayAndConfirm(owner.NetId, choiceId, gate, showLocal);
        }
        bool released = await gate.Completion.Task;
        return released && ReferenceEquals(_current, session);
    }

    /// <summary>表现资源出错时记录原因，让已完成的选择仍能在所有端正常结算。</summary>
    private static async Task PlayVisual(Func<Task> showLocal)
    {
        try { await showLocal(); }
        catch (Exception error) { Log.Warn($"[GoodFriend] 碎瓶动画提前结束：{error}"); }
    }

    /// <summary>追踪一次碎瓶中无需再等待的玩家，并让所有等待这次结果的调用共享主机的放行结果。</summary>
    private sealed class Gate
    {
        internal ulong? Friend;
        // 断线者与已经看完动画的人都无需再等待。
        internal readonly HashSet<ulong> Finished = [];
        internal readonly TaskCompletionSource<bool> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>接收早于本机动画的回执；同一战斗内保留结果，使重复回执和重入都只放行一次。</summary>
    private sealed class Session
    {
        internal readonly CombatState State;
        private readonly INetGameService _net;
        private readonly RunLobby _lobby;
        private readonly RunLocation _location;
        private readonly Dictionary<(ulong Owner, uint Choice), Gate> _gates = [];

        internal Session(CombatState state, INetGameService net, RunLobby lobby)
        {
            State = state;
            _net = net;
            _lobby = lobby;
            _location = state.RunState.RunLocation;
            _net.RegisterMessageHandler<BottleShatterMessage>(Receive);
            _lobby.RemotePlayerDisconnected += PeerLeft;
            _lobby.LocalPlayerDisconnected += Close;
        }

        internal Gate Get(ulong owner, uint choice)
        {
            if (_gates.TryGetValue((owner, choice), out var existing)) return existing;
            var gate = new Gate();
            gate.Finished.UnionWith(State.Players.Select(p => p.NetId).Except(_lobby.PlayerIds));
            _gates.Add((owner, choice), gate);
            return gate;
        }

        internal async Task PlayAndConfirm(ulong owner, uint choice, Gate gate, Func<Task> showLocal)
        {
            if (TestMode.IsOff) await PlayVisual(showLocal);
            if (!ReferenceEquals(this, _current) || gate.Completion.Task.IsCompleted) return;
            if (_net.Type == NetGameType.Host)
            {
                gate.Finished.Add(_net.NetId);
                TryRelease(owner, choice, gate);
            }
            else _net.SendMessage(new BottleShatterMessage(_location, owner, choice, false));
        }

        private void Receive(BottleShatterMessage message, ulong sender)
        {
            if (!_location.Equals(message.Location) || !State.Players.Any(p => p.NetId == message.Owner)) return;
            if (_net.Type == NetGameType.Host && !message.Released)
            {
                var gate = Get(message.Owner, message.Choice);
                gate.Finished.Add(sender);
                TryRelease(message.Owner, message.Choice, gate);
            }
            else if (message.Released && _net is INetClientGameService client && sender == client.NetClient?.HostNetId)
                Get(message.Owner, message.Choice).Completion.TrySetResult(true);
        }

        internal void TryRelease(ulong owner, uint choice, Gate gate)
        {
            if (_net.Type != NetGameType.Host || gate.Friend is not ulong friend || gate.Completion.Task.IsCompleted
                || !gate.Finished.Contains(owner) || !gate.Finished.Contains(friend)) return;
            _net.SendMessage(new BottleShatterMessage(_location, owner, choice, true));
            gate.Completion.TrySetResult(true);
        }

        private void PeerLeft(ulong player)
        {
            if (_net.Type != NetGameType.Host) return;
            foreach (var (key, gate) in _gates)
            {
                gate.Finished.Add(player);
                TryRelease(key.Owner, key.Choice, gate);
            }
        }

        internal void Dispose()
        {
            _net.UnregisterMessageHandler<BottleShatterMessage>(Receive);
            _lobby.RemotePlayerDisconnected -= PeerLeft;
            _lobby.LocalPlayerDisconnected -= Close;
            foreach (var gate in _gates.Values) gate.Completion.TrySetResult(false);
            _gates.Clear();
        }
    }
}

/// <summary>从菜单直接离开时原版只重置战斗，同样需要结束碎瓶动画的等待。</summary>
[HarmonyPatch(typeof(CombatManager), nameof(CombatManager.Reset))]
internal static class BottleShatterResetPatch
{
    [HarmonyPrefix]
    private static void Prefix() => BottleShatterSync.Close();
}

/// <summary>同一条可靠消息用于客户端回执及主机放行。发送者身份由原版网络提供。</summary>
public struct BottleShatterMessage(RunLocation location, ulong owner, uint choice, bool released) : INetMessage
{
    internal RunLocation Location = location;
    internal ulong Owner = owner;
    internal uint Choice = choice;
    internal bool Released = released;
    // 客户端只向主机报告；主机的群发由网络服务直接送达各个客户端。
    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => true;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.VeryDebug;

    public readonly void Serialize(PacketWriter writer)
    {
        Location.Serialize(writer);
        writer.WriteULong(Owner);
        writer.WriteUInt(Choice);
        writer.WriteBool(Released);
    }

    public void Deserialize(PacketReader reader)
    {
        Location.Deserialize(reader);
        Owner = reader.ReadULong();
        Choice = reader.ReadUInt();
        Released = reader.ReadBool();
    }
}
