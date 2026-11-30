using Godot;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Vfx.Cards;
using MegaCrit.Sts2.Core.TestSupport;

namespace GoodFriend;

/// <summary>复用原版移牌特效展示碎瓶结果。展示模型不进入任何玩家的牌堆。</summary>
internal static class BottleShatterPresentation
{
    // 先留出阅读牌名的时间，再按原版移牌时序在斩击后收走牌面。
    private const float RevealSeconds = 0.5f;
    private const float RemoveCardDelay = 0.4f;

    internal static async Task Play(Player owner)
    {
        if (TestMode.IsOn || NonInteractiveMode.IsActive || NCombatRoom.Instance?.Ui is not { } ui
            || !ui.IsInsideTree()) return;

        var result = ModelDb.Card<GfShatter>().ToMutable();
        result.Owner = owner;
        var card = NCard.Create(result, ModelVisibility.Visible);
        if (card == null) return;

        // 单独的中心锚点随战斗界面退出，也避免被其他卡牌预览挤到旁边。
        var center = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        center.TreeExiting += () => closed.TrySetResult();
        try
        {
            ui.AddChild(center);
            center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.Center);
            center.AddChild(card);
            card.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
            var reveal = await Task.WhenAny(Cmd.Wait(RevealSeconds), closed.Task);
            await reveal;
            if (closed.Task.IsCompleted) return;

            var effect = NCardRemoveVfx.Create(card);
            if (effect == null) return;
            var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            effect.TreeExited += () => finished.TrySetResult();
            center.AddChild(effect);

            // 牌面先退场，原版粒子还会继续播放。特效节点实际退出后才确认播完。
            var slash = await Task.WhenAny(Cmd.Wait(RemoveCardDelay), closed.Task, finished.Task);
            await slash;
            card.QueueFreeSafely();
            card = null;
            await Task.WhenAny(finished.Task, closed.Task);
        }
        finally
        {
            card?.QueueFreeSafely();
            center.QueueFreeSafely();
        }
    }
}
