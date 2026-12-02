using HarmonyLib;
using MegaCrit.Sts2.Core.Runs;

namespace GoodFriend;

/// <summary>多人新战局完成原版初始牌组设置后，为尚未持有《好多人啊》的玩家补发该牌。</summary>
[HarmonyPatch(typeof(RunManager), nameof(RunManager.SetUpNewMultiplayer))]
internal static class StartingDeckPatch
{
    // 这里位于初始牌组修正之后，继续已有战局走独立入口。
    private static void Postfix(RunState state)
    {
        if (state.Players.Count < 2) return;
        foreach (var player in state.Players)
        {
            if (player.Deck.Cards.Any(card => card is GfCrowd)) continue;
            var starter = state.CreateCard<GfCrowd>(player);
            starter.FloorAddedToDeck = 1;
            player.Deck.AddInternal(starter, silent: true);
        }
    }
}
