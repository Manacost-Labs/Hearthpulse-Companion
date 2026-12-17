namespace Hearthpulse.Core.Battlegrounds.Effects.Attack;

/// <summary>
/// Sin'dorei Straight Shot (BG25_016): "Divine Shield, Windfury. Rally: Remove Taunt, Reborn, and Resilient from the
/// target." Golden: same text (only the stats double). Patch 37.2.2 (build 260263) partly reverted 37.2's "Remove all
/// Bonus Keywords": the target keeps Divine Shield, Windfury and Venomous. Divine Shield and Windfury of this minion are
/// captured keywords; the keywords are removed before damage, so a target killed by this attack does not come back.
/// </summary>
[CardEffect("BG25_016")]
internal sealed class SindoreiStraightShot : CombatEffect
{
    /// <summary>The keywords the Rally removes.</summary>
    internal const Keyword Removed = Keyword.Taunt | Keyword.Reborn | Keyword.Resilient;

    public override void OnAttack(Fight fight, Unit self, Unit target) => fight.RemoveKeywords(target, Removed);
}
