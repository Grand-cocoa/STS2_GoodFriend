using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace GoodFriend;

/// <summary>战斗中流转的同一张状态牌。持有人由牌的归属决定，转手次数随实例参与联机校验。</summary>
public sealed class GfPot() : TransientCard(-1, CardType.Status, TargetType.None, CardRarity.Status)
{
    public override CardPoolModel Pool => ModelDb.CardPool<StatusCardPool>();
    public override IEnumerable<CardKeyword> CanonicalKeywords => [CardKeyword.Unplayable];
    protected override bool IsPlayable => false;

    [SavedProperty]
    public int GfPotPassCount { get; private set; }

    internal (int Holder, int Enemies) DamageAtExplosion => HotPotRules.Damage(GfPotPassCount, IsUpgraded);

    /// <summary>只在原版交牌命令成功将锅交给队友后记一次，包括对方手满而落入弃牌堆。</summary>
    internal void CountPass() => GfPotPassCount++;

    /// <summary>普通牌面、升级预览及爆炸共用同一套数值，不另外维护一份显示计数。</summary>
    protected override void AddExtraArgsToDescription(LocString description)
    {
        base.AddExtraArgsToDescription(description);
        var damage = DamageAtExplosion;
        description.Add("HolderDamage", damage.Holder);
        description.Add("EnemyDamage", damage.Enemies);
        description.Add("HolderIncrease", HotPotRules.HolderIncrease(IsUpgraded));
        description.Add("EnemyIncrease", HotPotRules.EnemyIncrease(IsUpgraded));
    }
}
