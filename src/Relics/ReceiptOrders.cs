using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Game;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;
using MegaCrit.Sts2.Core.Runs;

namespace GoodFriend;

/// <summary>原版先在买家本地执行购买。涉及小票时，让所有端按主机看到的顺序调用原版购买流程。</summary>
internal sealed class ReceiptOrders
{
    private static ReceiptOrders? _current;
    private static RunLocationTargetedMessageBuffer? _receiver;
    private readonly MerchantSynchronizer _shop;
    private readonly INetGameService _net;
    private readonly RunLocationTargetedMessageBuffer _buffer;
    private readonly Queue<ulong> _order = new();
    private readonly Dictionary<ulong, Queue<Request>> _requests = new();
    private bool _processing;

    // 每个玩家自己的请求有序到达，跨玩家的先后由主机的可靠消息确定。
    private sealed record Request(MerchantInventory Inventory, uint Entry, TaskCompletionSource<bool> Completion);

    private ReceiptOrders(MerchantSynchronizer shop, RunManager run)
    {
        _shop = shop;
        _net = run.NetService;
        _buffer = run.RunLocationTargetedBuffer;
    }

    // 慢端进店之前也可能先收到主机发号。提前注册，让原版按房间缓存并在入场后投递。
    internal static void Listen(RunManager run)
    {
        Stop();
        if (run.NetService.Type != NetGameType.Client) return;
        _receiver = run.RunLocationTargetedBuffer;
        _receiver.RegisterMessageHandler<ReceiptOrderMessage>(Receive);
    }

    internal static void Stop()
    {
        Close();
        _receiver?.UnregisterMessageHandler<ReceiptOrderMessage>(Receive);
        _receiver = null;
    }

    internal static void Begin(MerchantSynchronizer shop)
    {
        Close();
        var run = RunManager.Instance;
        if (run.NetService?.Type is not (NetGameType.Host or NetGameType.Client)) return;
        var local = shop.GetLocalInventory();
        if (local.IsBlitzShop) return;
        var players = local.Player.RunState.Players;
        if (players.Any(p => p.GetRelic<GfReceipt>() != null ||
            shop.GetInventoryFor(p).RelicEntries.Any(entry => entry.Model is GfReceipt)))
            _current = new ReceiptOrders(shop, run);
    }

    internal static void Close()
    {
        if (_current is not { } session) return;
        _current = null;
        foreach (var pending in session._requests.Values.SelectMany(queue => queue))
            pending.Completion.TrySetResult(false);
    }

    internal static Task<bool>? Enqueue(MerchantSynchronizer shop, Player buyer, uint entry)
    {
        if (_current is not { } session || session._shop != shop) return null;
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!session._requests.TryGetValue(buyer.NetId, out var queue))
            session._requests.Add(buyer.NetId, queue = new Queue<Request>());
        queue.Enqueue(new Request(shop.GetInventoryFor(buyer), entry, completion));
        if (session._net.Type == NetGameType.Host)
        {
            session._order.Enqueue(buyer.NetId);
            session._net.SendMessage(new ReceiptOrderMessage { Location = session._buffer.CurrentLocation, Buyer = buyer.NetId });
        }
        session.Process();
        return completion.Task;
    }

    private static void Receive(ReceiptOrderMessage message, ulong sender)
    {
        if (_current is not { } session || session._buffer.CurrentLocation != message.Location ||
            session._net is not INetClientGameService client || client.NetClient?.HostNetId != sender) return;
        session._order.Enqueue(message.Buyer);
        session.Process();
    }

    private void Process()
    {
        if (!_processing) _ = ProcessQueue();
    }

    /// <summary>顺序通知和原版购买消息可能先后颠倒。两者齐备才扣款，取消删牌也会释放下一笔。</summary>
    private async Task ProcessQueue()
    {
        _processing = true;
        try
        {
            while (_current == this && _order.TryPeek(out ulong buyer) &&
                   _requests.TryGetValue(buyer, out var requests) && requests.TryDequeue(out var request))
            {
                _order.Dequeue();
                try
                {
                    bool bought = await request.Inventory.TryPurchaseEntryWithIdUnsynchronized(request.Entry);
                    request.Completion.TrySetResult(bought);
                }
                catch (Exception error)
                {
                    request.Completion.TrySetException(error);
                }
            }
        }
        finally
        {
            _processing = false;
        }
    }
}

/// <summary>仅同步购买次序，商品编号、删牌选项和购买资格仍由游戏处理。</summary>
public struct ReceiptOrderMessage : INetMessage, IRunLocationTargetedMessage
{
    public RunLocation Location { get; set; }
    internal ulong Buyer;
    public readonly bool ShouldBroadcast => false;
    public readonly bool ShouldBuffer => true;
    public readonly NetTransferMode Mode => NetTransferMode.Reliable;
    public readonly LogLevel LogLevel => LogLevel.VeryDebug;

    public readonly void Serialize(PacketWriter writer)
    {
        writer.Write(Location);
        writer.WriteULong(Buyer);
    }

    public void Deserialize(PacketReader reader)
    {
        Location = reader.Read<RunLocation>();
        Buyer = reader.ReadULong();
    }
}

[HarmonyPatch(typeof(RunManager), "InitializeShared")]
internal static class ReceiptListen
{
    private static void Postfix(RunManager __instance) => ReceiptOrders.Listen(__instance);
}

[HarmonyPatch(typeof(MerchantSynchronizer), nameof(MerchantSynchronizer.OnMerchantEntered))]
internal static class ReceiptEnter
{
    private static void Postfix(MerchantSynchronizer __instance) => ReceiptOrders.Begin(__instance);
}

[HarmonyPatch(typeof(MerchantSynchronizer), "PurchaseEntry")]
internal static class ReceiptPurchase
{
    private static bool Prefix(MerchantSynchronizer __instance, Player player, uint entryId, ref Task<bool> __result)
    {
        var ordered = ReceiptOrders.Enqueue(__instance, player, entryId);
        if (ordered == null) return true;
        __result = ordered;
        return false;
    }
}

[HarmonyPatch(typeof(MerchantSynchronizer), nameof(MerchantSynchronizer.OnMerchantExited))]
internal static class ReceiptExit
{
    private static void Prefix() => ReceiptOrders.Close();
}

[HarmonyPatch(typeof(MerchantSynchronizer), nameof(MerchantSynchronizer.Dispose))]
internal static class ReceiptDispose
{
    private static void Prefix() => ReceiptOrders.Stop();
}
