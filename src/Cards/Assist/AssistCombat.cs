namespace GoodFriend;

/// <summary>为「助攻」在致死伤害时登记赏金，敌人确认死亡后依次支付每份标记。</summary>
public sealed partial class FriendCombat
{
    private readonly Dictionary<Creature, (Player Killer, Player[] Assistants)> _pendingAssists = [];

    private void RecordAssist(Player attacker, DamageResult result)
    {
        if (!result.WasTargetKilled || result.Receiver.Side != CombatSide.Enemy) return;
        // 按实际承伤者读取可见标记；保留重复出牌者，死亡确认后逐份支付。
        var assistants = result.Receiver.GetPowerInstances<GfAssistPower>()
            .Select(mark => mark.Applier?.Player).OfType<Player>()
            .Where(player => player != attacker).ToArray();
        if (assistants.Length > 0) _pendingAssists[result.Receiver] = (attacker, assistants);
    }

    private async Task SettleAssist(Creature target, bool prevented)
    {
        if (!_pendingAssists.Remove(target, out var claim) || prevented) return;
        foreach (var assistant in claim.Assistants)
        {
            await PlayerCmd.GainGold(GfAssistPower.AssistantGold, assistant);
            await PlayerCmd.GainGold(GfAssistPower.KillerGold, claim.Killer);
        }
    }

    private async Task ExpireAssistMarks()
    {
        // 沿用玩家方回合末的到期时点，同时移除血条图标及其对应的赏金资格。
        var marks = _combat.Enemies.SelectMany(enemy => enemy.GetPowerInstances<GfAssistPower>()).ToArray();
        foreach (var mark in marks) await PowerCmd.Remove(mark);
    }
}
