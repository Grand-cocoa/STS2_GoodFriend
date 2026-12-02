// 将联机卡池接入商店的库存生成和货架界面。
using System.Runtime.CompilerServices;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;

namespace GoodFriend;

/// <summary>为多人战局的无色卡货架增加一个联机卡槽，并记录它可使用的已解锁卡池。</summary>
[HarmonyPatch(typeof(MerchantInventory), "GetDefaultColorlessCardEntries", typeof(Player))]
internal static class CoopShop
{
    internal static readonly ConditionalWeakTable<MerchantCardEntry, List<CardModel>> Pools = new();

    private static void Postfix(Player player, List<MerchantCardEntry> __result)
    {
        if (player.RunState.Players.Count < 2) return;
        var pool = MultiplayerPool.Unlocked(player, ModelDb.AllCardPools)
            .Where(card => card.Rarity is CardRarity.Common or CardRarity.Uncommon or CardRarity.Rare)
            .ToList();
        if (pool.Count == 0) return;
        var extra = new MerchantCardEntry(player, pool, CardRarity.Uncommon);
        Pools.Add(extra, pool);
        if (__result.Any(entry => entry.IsStocked)) extra.Populate(null);
        __result.Add(extra);
    }
}

/// <summary>用商店随机数为额外联机卡槽选牌，尽量避开已有库存，并通过原版钩子处理结果和计算售价。</summary>
[HarmonyPatch(typeof(MerchantCardEntry), nameof(MerchantCardEntry.Populate))]
internal static class CoopStockPatch
{
    private static readonly Action<MerchantCardEntry, CardCreationResult?> SetStock =
        AccessTools.PropertySetter(typeof(MerchantCardEntry), nameof(MerchantCardEntry.CreationResult))
            .CreateDelegate<Action<MerchantCardEntry, CardCreationResult?>>();

    private static bool Prefix(MerchantCardEntry __instance, MerchantInventory? inventory)
    {
        if (!CoopShop.Pools.TryGetValue(__instance, out var pool)) return true;
        var player = __instance.Player;
        var displayed = inventory?.CardEntries.Select(e => e.CreationResult?.Card.Id).ToHashSet();
        var available = displayed == null ? pool : pool.Where(c => !displayed.Contains(c.Id)).ToList();
        if (available.Count == 0) available = pool;
        var chosen = available[player.PlayerRng.Shops.NextInt(available.Count)];
        var original = player.RunState.CreateCard(chosen, player);
        var results = new List<CardCreationResult> { new(original) };
        Hook.ModifyMerchantCardCreationResults(player.RunState, player, results);
        var modified = results.FirstOrDefault();
        SetStock(__instance, modified != null && pool.Any(c => c.Id == modified.Card.Id) ? modified : new(original));
        __instance.CalcCost();
        return false;
    }
}

/// <summary>初始化商店界面时为联机卡牌扩展无色卡货架，给额外库存提供一个展示位置。</summary>
[HarmonyPatch(typeof(NMerchantInventory), nameof(NMerchantInventory.Initialize))]
internal static class CoopShelfPatch
{
    private static void Prefix(NMerchantInventory __instance, MerchantInventory inventory)
    {
        if (!inventory.ColorlessCardEntries.Any(e => CoopShop.Pools.TryGetValue(e, out _))) return;
        var row = __instance.GetNode<Control>("%ColorlessCards");
        if (row.GetChildCount() >= inventory.ColorlessCardEntries.Count) return;
        var first = row.GetChild<NMerchantCard>(0);
        var last = row.GetChild<NMerchantCard>(row.GetChildCount() - 1);
        var step = row.GetChild<NMerchantCard>(1).Position - first.Position;
        var right = last.Position;
        // 向左扩展货架，右侧已有遗物和药水的位置。
        foreach (var slot in row.GetChildren().OfType<NMerchantCard>()) slot.Position -= step;
        var extra = GD.Load<PackedScene>(last.SceneFilePath).Instantiate<NMerchantCard>();
        row.AddChild(extra);
        extra.Position = right;
    }
}
