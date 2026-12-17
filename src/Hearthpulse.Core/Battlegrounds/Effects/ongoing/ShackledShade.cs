using Hearthpulse.Core.Battlegrounds.Effects.Deaths;

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// Shackled Shade (BG37_876): "Whenever a friendly Deathrattle minion dies, your Undead have +3 Attack this game (wherever
/// they are)." Golden: "+6 Attack" (patch 37.2.2; it was +2 and +4). After each friendly death of a minion with a Deathrattle (printed or given), living
/// Undead get the Attack and Undead summoned later this fight get it on arrival (<see cref="TribeArmy.Give"/>). The amount
/// is the captured TAG_SCRIPT_DATA_NUM_1 (2 in the log of 2026-12-02, before 37.2.2), else the text.
/// </summary>
[CardEffect("BG37_876")]
internal sealed class ShackledShade : CombatEffect
{
    public override void AfterFriendlyDeath(Fight fight, Unit self, Unit dead)
    {
        if (dead.HasDeathrattle)
        {
            TribeArmy.Give(fight, self.Side, Tribe.Undead, DeathKit.Shown1(self, 3, 6), 0);
        }
    }
}
