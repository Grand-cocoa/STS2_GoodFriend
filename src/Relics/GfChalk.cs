using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Enchantments;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.HoverTips;

namespace GoodFriend;

/// <summary>拾取时只做一次选牌。遗物和附魔牌共用原版附魔提示链，避免重复插入状态。</summary>
public sealed class GfChalk : FriendRelic
{
    public override RelicRarity Rarity => RelicRarity.Common;
    public override bool HasUponPickupEffect => true;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromEnchantment<GfInsight>();

    public override async Task AfterObtained()
    {
        var prefs = new CardSelectorPrefs(CardSelectorPrefs.EnchantSelectionPrompt, 1);
        var cards = await CardSelectCmd.FromDeckForEnchantment(Owner, ModelDb.Enchantment<GfInsight>(), 1, prefs);
        foreach (var card in cards)
        {
            CardCmd.Enchant<GfInsight>(card, 1);
            CardCmd.Preview(card);
        }
    }
}

/// <summary>附魔随战斗牌的副本重置。按实际命中的顺序寻找首个完全挡下正伤害的敌人。</summary>
public sealed class GfInsight : EnchantmentModel
{
    public override bool CanEnchantCardType(CardType cardType) => cardType == CardType.Attack;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<GfWeakSpotPower>()];

    public override async Task AfterAttack(PlayerChoiceContext choiceContext, AttackCommand command)
    {
        if (Status != EnchantmentStatus.Normal || command.ModelSource != Card) return;
        // 等整次攻击结束再挂标记，避免同一次多段攻击的下一段提前把标记用掉。
        var hit = command.Results.SelectMany(hits => hits).FirstOrDefault(result =>
            result.Receiver.Side == CombatSide.Enemy && result.WasFullyBlocked && result.BlockedDamage > 0);
        if (hit == null) return;
        Status = EnchantmentStatus.Disabled;
        if (hit.Receiver.IsAlive && !hit.Receiver.HasPower<GfWeakSpotPower>())
            await PowerCmd.Apply<GfWeakSpotPower>(choiceContext, hit.Receiver, 1, command.Attacker, Card);
    }
}

/// <summary>下次受到伤害时，在原版结算格挡前清空格挡并消耗标记，包括中毒等非攻击伤害。</summary>
public sealed class GfWeakSpotPower : FriendPower
{
    internal override string Illustration => "GF_WEAK_SPOT";
    public override PowerType Type => PowerType.Debuff;
    public override PowerStackType StackType => PowerStackType.Single;

    public override async Task BeforeDamageReceived(PlayerChoiceContext choiceContext, Creature target,
        decimal amount, ValueProp props, Creature? dealer, CardModel? cardSource)
    {
        // 原版对全场状态派发此回调，修正后不足 1 点的伤害按 0 点结算。
        if (target != Owner || amount < 1m) return;

        // 破盾可能引起追加伤害，先移除标记以免重复触发。没有格挡时也消耗本次标记。
        await PowerCmd.Remove(this);
        if (target.Block > 0)
            await CreatureCmd.LoseBlock(choiceContext, target, target.Block, dealer);
    }
}
