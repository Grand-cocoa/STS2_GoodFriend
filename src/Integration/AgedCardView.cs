using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.UI;
using MegaCrit.Sts2.Core.Nodes.Cards;

namespace GoodFriend;

/// <summary>只在可见的老旧牌上附加纸面层。原画与文字仍由原版卡牌节点管理。</summary>
internal static class AgedCardView
{
    private const string WearPath = "res://GoodFriend/aged/wear.gd";
    private static GDScript? _renderer;

    internal static void Refresh(NCard card)
    {
        if (!card.IsNodeReady()) return;
        if (card.Visibility == ModelVisibility.Visible && card.Model is { } model
            && EventCardMarks.TryGetWear(model, out int texture, out int defect))
        {
            _renderer ??= ResourceLoader.Load<GDScript>(WearPath);
            _renderer?.Call("apply", card, texture, defect);
        }
        else Clear(card);
    }

    internal static void Clear(NCard card)
    {
        if (_renderer != null && card.HasMeta("goodfriend_print_layers"))
            _renderer.Call("clear", card);
    }
}

// 模型、可见性改变及首次就绪时都会重载，防止变牌或显示未知卡牌时沿用旧纹理。
[HarmonyPatch(typeof(NCard), "Reload")]
internal static class AgedCardReload
{
    private static void Postfix(NCard __instance) => AgedCardView.Refresh(__instance);
}

// 检查页会在普通刷新后换入高清原画，套印采样也需要跟着切换分辨率。
[HarmonyPatch(typeof(NCard), nameof(NCard.SetPortraitTexture))]
internal static class AgedCardPortrait
{
    private static void Postfix(NCard __instance) => AgedCardView.Refresh(__instance);
}

[HarmonyPatch(typeof(NCard), nameof(NCard.OnFreedToPool))]
internal static class AgedCardRecycle
{
    private static void Prefix(NCard __instance) => AgedCardView.Clear(__instance);
}
