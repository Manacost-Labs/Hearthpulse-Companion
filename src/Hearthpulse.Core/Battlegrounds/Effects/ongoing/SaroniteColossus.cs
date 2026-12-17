using Hearthpulse.Core.Battlegrounds.Effects.Deaths;

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// Saronite Colossus (BG37_039): "Whenever you would summon an excess minion, give your highest-Health minion +12/+12."
/// Golden: "+24/+24" (patch 37.2.2; it was +10/+10 and +20/+20). Each summon refused for a full board (<see cref="CombatEffect.OnSummonDidNotFit"/>) buffs the living
/// friendly minion with the most Health (itself included; a tie is a random pick). The amount is the captured
/// TAG_SCRIPT_DATA_NUM_1/2 (10/10 in the log of 2026-12-02, before 37.2.2), else the text. A summon of several minions onto a full board
/// counts each one that does not fit (<see cref="Fight.SummonsOnFullBoard"/>; Catacomb Crasher in the same log).
/// </summary>
[CardEffect("BG37_039")]
internal sealed class SaroniteColossus : CombatEffect
{
    public override void OnSummonDidNotFit(Fight fight, Unit self)
    {
        using var alive = fight.RentAlive(self.Side);
        if (fight.Best(alive.Units, u => u.Health, self) is not { } highest)
        {
            return;
        }

        var (attack, health) = DeathKit.Shown(self, (12, 12), (24, 24));
        fight.Buff(highest, attack, health);
    }
}
