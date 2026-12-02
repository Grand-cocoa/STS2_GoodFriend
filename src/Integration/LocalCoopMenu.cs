using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;

namespace GoodFriend;

/// <summary>本地联机主菜单就绪后，关闭由未加载的 ItsLoading 模组遗留的离线启动遮罩。</summary>
[HarmonyPatch(typeof(NMainMenu), nameof(NMainMenu._Ready))]
internal static class LocalCoopMenu
{
    private static void Postfix(NMainMenu __instance)
    {
        if (!CommandLineHelper.HasArg("goodfriend-local-coop")) return;
        // 离线进程可能仍会启动创意工坊模组的 Godot 自动加载节点，即使该模组的 DLL 未加载。
        if (ModManager.Mods.Any(m => m.state == ModLoadState.Loaded && m.manifest?.id == "ItsLoading")) return;
        var splash = __instance.GetNodeOrNull<Node>("/root/LoadingBarBoot");
        if (splash?.HasMethod("takeover") != true) return;
        splash.CallDeferred("takeover");
        Log.Info("[GoodFriend] Local co-op main menu ready, dismissing the offline ItsLoading splash");
    }
}
