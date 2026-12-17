namespace Hearthpulse.Core.Battlegrounds.Effects.Attack;

/// <summary>
/// The Last One Standing (BG34_320): "Rally: Give a friendly minion of each type +{0}/+{1} permanently and improve this."
/// Golden: "... +{0}/+{1} permanently and improve this, twice." ("Permanently" only matters after combat.) Printed +8/+8
/// (patch 37.2.2; it was +10/+10).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>The current bonus is the captured TAG_SCRIPT_DATA_NUM_1/2 (what the text shows, earlier improvements included),
/// kept in <see cref="Unit.Counter"/>/<see cref="Unit.Counter2"/>; without it (a copy made in combat: Y'Shaarj, Reborn)
/// the printed +8/+8. Each run buffs the chosen minions by the current bonus and then improves it by the printed step
/// (real log 15.11.2026, build 255790, when it was +10/+10: script data 10 → 20 → 30, one Rally each; a fresh Y'Shaarj
/// copy starts at the printed value). Since 37.2.2 the step is assumed to be +8/+8. Golden: two runs in a row, each with
/// fresh picks and its own improvement (the step of the golden card is from its text; no golden one was in the logs).</item>
/// <item>Assumption (the exact selection rule is not on the card): for each minion type in a fixed order (Beast, Demon,
/// Dragon, Elemental, Mech, Murloc, Naga, Pirate, Quilboar, Undead, Aberration) one random living friendly minion of that
/// type is chosen, itself included; a minion is chosen at most once per trigger, and minions with fewer types are
/// preferred so that a single-type minion covers its type before a multi-type one (Amalgam-style, or this minion,
/// which has every type). The real log agrees: with this minion, five Mechs and an Aberration the buff went to this
/// minion once, one Mech and the Aberration.</item>
/// </list>
/// </remarks>
[CardEffect("BG34_320")]
internal sealed class TheLastOneStanding : CombatEffect
{
    private static readonly Tribe[] Types =
    [
        Tribe.Beast, Tribe.Demon, Tribe.Dragon, Tribe.Elemental, Tribe.Mech, Tribe.Murloc,
        Tribe.Naga, Tribe.Pirate, Tribe.Quilboar, Tribe.Undead, Tribe.Aberration,
    ];

    // Printed bonus, and the step of each improvement (normal and golden).
    private const int Printed = 8;

    public override void OnAttack(Fight fight, Unit self, Unit target)
    {
        for (var time = 0; time < self.Pick(1, 2); time++)
        {
            var attack = self.Counter > 0 ? self.Counter : Printed;
            var health = self.Counter2 > 0 ? self.Counter2 : Printed;
            using var chosen = fight.RentUnits();
            Choose(fight, self, chosen.Units);
            foreach (var unit in chosen.Units)
            {
                fight.Buff(unit, attack, health);
            }

            self.Counter = attack + Printed;
            self.Counter2 = health + Printed;
        }
    }

    // For each type, a random one of the living minions of it not chosen yet that have the fewest types (board order).
    private static void Choose(Fight fight, Unit self, List<Unit> chosen)
    {
        using var rented = fight.RentUnits();
        var fewestTyped = rented.Units;
        foreach (var type in Types)
        {
            var fewest = int.MaxValue;
            foreach (var unit in self.Side.Minions)
            {
                if (unit.IsAlive && unit.Is(type) && !chosen.Contains(unit))
                {
                    fewest = Math.Min(fewest, TypeCount(unit));
                }
            }

            fewestTyped.Clear();
            foreach (var unit in self.Side.Minions)
            {
                if (unit.IsAlive && unit.Is(type) && !chosen.Contains(unit) && TypeCount(unit) == fewest)
                {
                    fewestTyped.Add(unit);
                }
            }

            if (fight.RandomOf(fewestTyped, self) is { } pick)
            {
                chosen.Add(pick);
            }
        }
    }

    private static int TypeCount(Unit unit) => System.Numerics.BitOperations.PopCount((uint)(unit.Tribes & Tribe.All));
}
