namespace Hearthpulse.Core.Battlegrounds.Effects.Timewarped;

/// <summary>
/// Timewarped Nellie's Ship (BG34_Giant_074t): "At the start of each turn, Discover a Pirate to crew the ship.
/// Deathrattle: Summon and get that Pirate." Golden: "Discover 2 Pirates ... Summon and get those Pirates."
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Our ship: the crew is the Pirate(s) the player picked in the ship's Discover on the latest turn
/// (<see cref="SimMinion.Crew"/>, recorded by the tracker from the player's own pick), each summoned in the ship's slot
/// as the fresh card, then a copy added to the hand. Without a recorded pick we summon nothing.</item>
/// <item>The opponent's ship: estimate the hidden pick only for a ship that has gained a Deathrattle. Power.log
/// 14.12 22:05 #4/7, L864912: no tag, no trigger. 20.12 L249648: the golden ship gained DEATHRATTLE and triggered
/// at L252771 and L252856. Estimate one random Pirate up to the Tavern tier per crew member.</item>
/// </list>
/// </remarks>
[CardEffect("BG34_Giant_074t")]
internal sealed class TimewarpedNelliesShip : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var side = self.Side;
        var crew = self.Spec.Crew;
        if (crew.Count > 0)
        {
            foreach (var pirate in crew)
            {
                fight.SummonAt(self, pirate);
                fight.AddToHand(side, pirate.CardId, pirate);
            }

            return;
        }

        // EffectsFor excludes uncrewed ships. Exact copies keep the earned Deathrattle but have no entity id.
        if (!side.IsOpponent)
        {
            return;
        }

        for (var i = self.Pick(1, 2); i > 0; i--)
        {
            if (PiratePool.Draw(fight, self, side.Info.TavernTier) is { } pirate)
            {
                fight.SummonAt(self, pirate);
                fight.AddToHand(side, pirate.CardId, pirate);
            }
        }
    }
}
