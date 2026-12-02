namespace GoodFriend;

/// <summary>只在选项界面展示的临时牌，由原版选择器同步玩家的选择。</summary>
public abstract class ChoicePreviewCard(CardType type = CardType.Skill) : TransientCard(0, type, TargetType.Self)
{
    protected sealed override bool IsPlayable => false;

    /// <summary>选项关闭后移除所有预览牌，避免它们留在本场战斗中。</summary>
    internal static async Task<CardModel?> Pick(PlayerChoiceContext ctx, Player chooser, IReadOnlyList<CardModel> options)
    {
        try
        {
            return await CardSelectCmd.FromChooseACardScreen(ctx, options, chooser);
        }
        finally
        {
            foreach (CardModel preview in options) chooser.Creature.CombatState?.RemoveCard(preview);
        }
    }
}
