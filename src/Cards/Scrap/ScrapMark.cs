using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;

namespace GoodFriend;

/// <summary>实牌和预览副本显示同一份「回收」，包括回合末结算后保留的标签。</summary>
internal sealed class ScrapMark(CardModel card, ScrapClaims<Player, CardModel> claims)
{
    private static readonly ConditionalWeakTable<CardModel, CardModel> Previews = new();
    internal static LocString Label => new("cards", "GF_SCRAP.reclaim.title");

    internal static ScrapMark? Find(CardModel candidate)
    {
        if (candidate.Type != CardType.Status) return null;
        var real = Previews.TryGetValue(candidate, out var original) ? original : candidate;
        var claims = FriendCombat.ScrapFor(real);
        return claims?.HasLabel(real) == true ? new ScrapMark(real, claims) : null;
    }

    internal static void LinkDisplay(CardModel original, CardModel preview)
    {
        if (original.Type != CardType.Status) return;
        var real = Previews.TryGetValue(original, out var source) ? source : original;
        if (real.Pile?.IsCombatPile == true) Previews.Add(preview, real);
    }

    // 详情界面的克隆没有实际牌堆，原版不会为它查询战斗关键词。
    internal static bool PreviewHasEthereal(CardModel preview) =>
        preview.Type == CardType.Status && Previews.TryGetValue(preview, out var real)
            && FriendCombat.ScrapFor(real)?.Active == true;

    internal IEnumerable<IHoverTip> HoverTips
    {
        get
        {
            var lines = new List<string>();
            foreach (var (collector, amount) in claims.LabelRewardsFor(card))
            {
                var line = new LocString("cards", "GF_SCRAP.reclaim.description");
                line.Add("ApplierName", PlatformUtil.GetPlayerName(RunManager.Instance.NetService.Platform, collector.NetId));
                line.Add("BlockAmount", amount);
                lines.Add(line.GetFormattedText());
            }
            if (lines.Count > 0) yield return new HoverTip(Label, string.Join("\n", lines));
        }
    }
}
