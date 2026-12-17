namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

// Pool minions with a "whenever" trigger that came back to the pool in patch 37.2 (TASK-2026-12-02 P4). From the English
// text and golden text of HearthstoneJSON enUS build 258741; no log of the owner has one of them in a fight.

/// <summary>
/// Thundering Abomination (BG30_124): "Whenever you summon an Undead, gain +3/+3 permanently. (+9/+9 if it doesn't fit!)"
/// Golden: "+6/+6 … (+18/+18 if it doesn't fit!)" (patch 37.2.2; it was +2/+2 and +6/+6).
/// </summary>
/// <remarks>
/// Every other friendly Undead summoned while it lives (reborn copies included), and every friendly Undead summon lost to
/// a full board (<see cref="Fight.ExcessSummon"/>, an Amalgam counts).
/// </remarks>
[CardEffect("BG30_124")]
internal sealed class ThunderingAbomination : CombatEffect
{
    public override void AfterFriendlySummoned(Fight fight, Unit self, Unit summoned)
    {
        if (self.IsAlive && summoned.Is(Tribe.Undead))
        {
            var bonus = self.Pick(3, 6);
            fight.Buff(self, bonus, bonus);
        }
    }

    public override void OnSummonDidNotFit(Fight fight, Unit self)
    {
        if (self.IsAlive && fight.ExcessSummon is { } excess && (excess.Tribes & Tribe.Undead) != 0)
        {
            var bonus = self.Pick(9, 18);
            fight.Buff(self, bonus, bonus);
        }
    }
}

/// <summary>
/// Catacomb Crasher (BG30_129): "Whenever you would summon an excess minion, give your minions +3/+2 permanently." Golden:
/// "+6/+4" (patch 37.2.2; it was +2/+2 and +4/+4). Each summon lost to a full board while it lives; every living friendly minion, itself included.
/// </summary>
[CardEffect("BG30_129")]
internal sealed class CatacombCrasher : CombatEffect
{
    public override void OnSummonDidNotFit(Fight fight, Unit self)
    {
        if (!self.IsAlive)
        {
            return;
        }

        var (attack, health) = (self.Pick(3, 6), self.Pick(2, 4));
        using var alive = fight.RentAlive(self.Side);
        foreach (var unit in alive.Units)
        {
            fight.Buff(unit, attack, health);
        }
    }
}

/// <summary>
/// Deflect-o-Bot (BGS_071): "Divine Shield. Whenever you summon a Mech during combat, gain +2 Attack and Divine Shield."
/// Golden (TB_BaconUps_123): "+4 Attack". Every other friendly Mech summoned while it lives; a Divine Shield it lacked is a
/// Bonus Keyword gained.
/// </summary>
[CardEffect("BGS_071")]
internal sealed class DeflectOBot : CombatEffect
{
    public override void WheneverFriendlySummoned(Fight fight, Unit self, Unit summoned)
    {
        if (self.IsAlive && summoned.Is(Tribe.Mech))
        {
            fight.Buff(self, self.Pick(2, 4), 0);
            fight.GiveKeywords(self, Keyword.DivineShield);
        }
    }
}

/// <summary>
/// Peggy Sturdybone (BG25_032): "Whenever a card is added to your hand, give another friendly Pirate +2/+2." Golden: "…
/// +2/+2, twice" (two picks). A random living friendly Pirate other than itself, while it lives.
/// </summary>
[CardEffect("BG25_032")]
internal sealed class PeggySturdybone : CombatEffect
{
    public override void AfterCardAddedToHand(Fight fight, Unit self, string cardId)
    {
        if (!self.IsAlive)
        {
            return;
        }

        for (var i = self.Pick(1, 2); i > 0; i--)
        {
            if (fight.RandomFriendly(self, Tribe.Pirate) is { } pirate)
            {
                fight.Buff(pirate, 2, 2);
            }
        }
    }
}
