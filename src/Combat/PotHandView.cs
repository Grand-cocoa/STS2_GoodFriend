using Godot;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.TestSupport;

namespace GoodFriend;

/// <summary>交锅后按实际归属和牌堆补齐本地手牌界面。</summary>
internal static class PotHandView
{
    // 原版手牌界面使用 -1 将收到的牌追加到末尾。
    private const int AppendToHand = -1;

    internal static void Refresh(GfPot pot, Player previousOwner)
    {
        try
        {
            if (TestMode.IsOn || NonInteractiveMode.IsActive) return;
            bool receivedLocally = LocalContext.IsMe(pot.Owner);
            if (!receivedLocally && !LocalContext.IsMe(previousOwner)) return;
            if (NCombatRoom.Instance?.Ui is not { } ui || !ui.IsNodeReady()
                || ui.Hand is not { } hand || !hand.IsNodeReady()) return;

            var holder = hand.GetCardHolder(pot);
            if (!receivedLocally || pot.Pile?.Type != PileType.Hand)
            {
                if (holder == null) return;

                // 原版移走卡面后可能留下旧槽位。只回收仍由这个槽位持有的卡面，保留原版飞牌特效。
                var node = holder.CardNode;
                bool stillAttached = GodotObject.IsInstanceValid(node) && node!.GetParent() == holder;
                hand.RemoveCardHolder(holder);
                if (stillAttached) node!.QueueFreeSafely();
                return;
            }

            if (holder != null)
            {
                // 原版已有卡面时，只重读转手后的伤害，避免重复加入手牌。
                holder.CardNode?.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
                return;
            }

            // 对方的手牌或弃牌没有本地卡面可供原版搬运，从原版卡牌池创建显示节点。
            var received = NCard.Create(pot, ModelVisibility.Visible);
            if (received == null) return;
            ui.AddChildSafely(received);
            received.Position = PileType.Hand.GetTargetPosition(received);
            received.UpdateVisuals(PileType.Hand, CardPreviewMode.Normal);
            hand.Add(received, AppendToHand);
        }
        catch (Exception error)
        {
            // 视图失败只影响本机显示。移交和伤害计数已经由战斗命令完成。
            Log.Warn($"[GoodFriend] 刷新锅的手牌显示失败：{error}");
        }
    }
}
