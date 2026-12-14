using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Saves.Runs;

namespace GoodFriend;

/// <summary>多人卡牌的基础模型，统一牌池、卡面路径和常用战斗操作。</summary>
public abstract class FriendCard(int cost, CardType type, CardRarity rarity, TargetType target, bool show = true)
    : CardModel(cost, type, rarity, target, show)
{
    // 在原版联机属性表中登记事件标记，同一个名字也可用于其他角色的卡牌存档。
    [SavedProperty(SerializationCondition.SaveIfNotTypeDefault)]
    public int GfEventFlags { get; set; }

    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    public override CardPoolModel Pool => ModelDb.CardPool<ColorlessCardPool>();
    public virtual string Art => Id.Entry;
    public override string PortraitPath => $"res://GoodFriend/art/{Art}.png";
    public override string BetaPortraitPath => PortraitPath;
    protected override string PortraitPngPath => PortraitPath;
    protected FriendCombat Rules => FriendCombat.For(CombatState!);
    protected int Level(int normal, int upgraded) => IsUpgraded ? upgraded : normal;
    protected Task<AttackCommand> Strike(PlayerChoiceContext ctx, CardPlay play, Creature target, decimal damage)
        => DamageCmd.Attack(damage).FromCard(this, play).Targeting(target)
            .WithHitFx("vfx/vfx_attack_slash").Execute(ctx);
    internal static Task Hit(PlayerChoiceContext ctx, Creature target, int amount, bool bypassBlock = false)
        => CreatureCmd.Damage(ctx, target, amount, ValueProp.Unpowered | (bypassBlock ? ValueProp.Unblockable : 0),
            null, null, null);
}
