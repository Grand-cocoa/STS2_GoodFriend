using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models.RelicPools;

namespace GoodFriend;

/// <summary>模组加载入口，负责安装 Harmony 补丁、将可随机获得的联机牌加入无色卡池并订阅多人战斗钩子与事件。</summary>
[ModInitializer(nameof(Initialize))]
public static class ModEntry
{
    public const string Id = "GoodFriend";

    public static void Initialize()
    {
        var assembly = typeof(ModEntry).Assembly;
        var harmony = new Harmony("goodfriend.coop.cards");
        try
        {
            harmony.PatchAll(assembly);
        }
        catch
        {
            harmony.UnpatchAll(harmony.Id);
            throw;
        }

        foreach (Type type in assembly.GetTypes()
                     .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(FriendCard)))
                     .OrderBy(t => t.FullName, StringComparer.Ordinal))
        {
            // 初始牌由 StartingDeckPatch 发放，临时牌由各玩法生成，随机卡池只登记普通联机牌。
            if (type != typeof(GfCrowd) && !type.IsSubclassOf(typeof(TransientCard)))
                ModHelper.AddModelToPool(typeof(ColorlessCardPool), type);
        }
        // 事件遗物单独登记，只有其余三件参与常规抽取。
        ModHelper.AddModelToPool(typeof(EventRelicPool), typeof(GfPhotographer));
        ModHelper.AddModelToPool(typeof(EventRelicPool), typeof(GfEmptyPot));
        ModHelper.AddModelToPool(typeof(SharedRelicPool), typeof(GfReceipt));
        ModHelper.AddModelToPool(typeof(SharedRelicPool), typeof(GfCapCollector));
        ModHelper.AddModelToPool(typeof(SharedRelicPool), typeof(GfChalk));
        ModHelper.SubscribeForCombatStateHooks(Id, state =>
            state.Players.Count > 1 ? [FriendCombat.For(state).Listener] : []);
        CombatManager.Instance.PlayerEndedTurn += FriendCombat.RecordEndTurnEnergy;
        CombatManager.Instance.PlayerUnendedTurn += FriendCombat.ForgetEndTurnEnergy;
        CombatManager.Instance.CombatSetUp += BottleShatterSync.OnCombatSetUp;
        CombatManager.Instance.CombatEnded += BottleShatterSync.OnCombatEnded;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion.Split('+', 2)[0] ?? assembly.GetName().Version!.ToString(3);
        Log.Info($"[GoodFriend] {version} initialized");
    }
}
