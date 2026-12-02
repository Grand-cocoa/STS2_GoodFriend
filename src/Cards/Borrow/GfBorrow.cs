using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models.Powers;

namespace GoodFriend;

/// <summary>下回合一定还：由队友决定出借能量或拒绝。</summary>
public sealed class GfBorrow() : TeammateCard(0, CardType.Skill, CardRarity.Uncommon)
{
    // 每笔借款由出借者支付 1 点，借款人立即获得 2 点；下回合归还本金。
    private const int Principal = 1;
    private const int BorrowerGain = 2;
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Exhaust];
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => [new BlockVar(4, ValueProp.Move)];

    /// <summary>悬停母牌时从借款人的视角展示结果，拒绝的格挡按原版牌面规则预览。</summary>
    protected override IEnumerable<IHoverTip> ExtraHoverTips
    {
        get
        {
            var agree = new LocString("cards", "GF_BORROW.agreeDescription");
            agree.Add("energyPrefix", EnergyIconHelper.GetPrefix(this));
            yield return new HoverTip(new LocString("cards", "GF_BORROW.agreeTitle"), agree);

            var decline = new LocString("cards", "GF_BORROW.declineDescription");
            var preview = DynamicVars.Clone(this);
            if (IsMutable) UpdateDynamicVarPreview(CardPreviewMode.Normal, null, preview);
            decline.Add(preview.Block);
            yield return new HoverTip(new LocString("cards", "GF_BORROW.declineTitle"), decline);
        }
    }

    protected override bool CanTargetTeammate(Player teammate) => teammate.PlayerCombatState?.Energy >= Principal;
    protected override bool IsPlayable => CombatState?.Players.Any(p => GetTeammate(p.Creature) != null) == true;
    protected override async Task PlayForTeammate(PlayerChoiceContext ctx, CardPlay play, Player friend)
    {
        var combat = CombatState!;
        var choice = await ChoicePreviewCard.Pick(ctx, friend,
            [combat.CreateCard<GfLend>(friend), combat.CreateCard<GfDecline>(friend)]);
        if (choice == null) return;
        if (choice is GfLend && CanTargetTeammate(friend))
        {
            await PlayerCmd.LoseEnergy(Principal, friend);
            await PlayerCmd.GainEnergy(BorrowerGain, Owner);
            await PowerCmd.Apply<EnergyNextTurnPower>(ctx, Owner.Creature, -Principal, Owner.Creature, this);
            await PowerCmd.Apply<EnergyNextTurnPower>(ctx, friend.Creature, Principal, Owner.Creature, this);
        }
        else await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, play);

        // 借款选择结算完毕后，升级版让出牌者和被询问的队友各抽一张。
        if (IsUpgraded)
        {
            await CardPileCmd.Draw(ctx, Owner);
            await CardPileCmd.Draw(ctx, friend);
        }
    }
}
