using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using Hearthpulse.Core.Battlegrounds.Effects.Player;
using Hearthpulse.Core.Battlegrounds.Effects.Rewards;
using Hearthpulse.Core.Battlegrounds.Effects.Spells;
using Hearthpulse.Core.Battlegrounds.Effects.Timewarped;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Timewarped;

/// <summary>
/// Timewarped Nellie's Ship and Jungle King, the Beetle bonus of Turquoise Skitterer and Ravaging Scorpid from their script
/// data, and Rallying Cry (TASK-2026-11-19 E5). Results are worked out by hand from the card text in each comment.
/// </summary>
public sealed class LeftoverTimewarpedTests
{
    private const string Ship = "BG34_Giant_074t";

    private static SimMinion ShipMinion(bool golden = false) =>
        Minion(golden ? 4 : 2, golden ? 12 : 6, cardId: Ship, tribes: Tribe.Beast | Tribe.Pirate, golden: golden, mechanics: CardMechanic.Deathrattle) with { EntityId = 77 };

    [Fact]
    public void Our_ship_summons_and_gets_its_recorded_crew()
    {
        // The crew P 3/4 is summoned in the ship's slot and a copy is added to the hand.
        var crewed = ShipMinion() with { Crew = [Minion(3, 4, cardId: "P", tribes: Tribe.Pirate)] };
        var result = Fight(Side(crewed), Side(Minion(10, 100, cardId: "E")), false, Effects(typeof(TimewarpedNelliesShip)));

        Assert.Single(result.Lines("summoned our P 3/4"));
        Assert.Contains("we get P", result.Log);
    }

    [Fact]
    public void Our_ship_without_a_crew_summons_nothing()
    {
        var result = Fight(Side(ShipMinion()), Side(Minion(10, 100, cardId: "E")), false, Effects(typeof(TimewarpedNelliesShip)));
        Assert.Empty(result.Lines("summoned our "));
    }

    [Fact]
    public void The_opponents_ship_crew_is_an_estimated_pirate_up_to_their_tier()
    {
        // Their golden ship's crew is hidden: two random Pirates of their Tavern tier or lower, each summoned and got.
        var theirs = Side(ShipMinion(golden: true)) with { TavernTier = 2 };
        var result = Fight(Side(Minion(10, 100, cardId: "K")), theirs, true, Effects(typeof(TimewarpedNelliesShip)));

        var summoned = result.Lines("summoned their ");
        Assert.Equal(2, summoned.Count);
        Assert.Equal(2, result.Log.Count(l => l.StartsWith("they get ", StringComparison.Ordinal)));
        Assert.All(summoned, line => Assert.Contains(PiratePool.Minions, p => p.TechLevel <= 2 && line.StartsWith($"summoned their {p.CardId} ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Their_golden_ship_with_one_free_slot_summons_once_but_triggers_peggy_twice()
    {
        // 20.12 #2/7 L252771–252863. Ruthless Pursuer enters play. The other Pirate is never
        // revealed. Two different synthetic second picks give the same visible result.
        var ship = Minion(16, 8, Keyword.Taunt, Ship, Tribe.Beast | Tribe.Pirate, golden: true, mechanics: CardMechanic.Deathrattle) with { EntityId = 77 };
        var peggy = Minion(2, 2, cardId: "BG25_032", tribes: Tribe.Pirate);
        var theirs = Side([ship, peggy, .. Enumerable.Repeat(Minion(0, 1), 5)]) with { TavernTier = 3 };
        Assert.Equal(SimInputs.ShipCrew, Assert.Single(CombatSimulator.ExplainEstimates(theirs, true)).Input);

        var first = PiratePool.IndexOf("BG37_232", theirs.TavernTier);
        foreach (var other in new[] { "BG32_236", "BG37_238" })
        {
            var second = PiratePool.IndexOf(other, theirs.TavernTier);
            var result = Fight(Side(Minion(8, 16)), theirs, true, Effects(typeof(TimewarpedNelliesShip), typeof(PeggySturdybone)), 0, first, 0, second);

            Assert.Single(result.Lines("summoned their "));
            Assert.Equal(["they get BG37_232", $"they get {other}"], result.Lines("they get "));
            var pirate = Assert.Single(result.Theirs, m => m.CardId == "BG37_232");
            Assert.Equal((8, 7), (pirate.Attack, pirate.Health));
        }
    }

    [Theory]
    [InlineData(6, false, false, 1)]
    [InlineData(10, false, false, 1)]
    [InlineData(10, true, false, 1)]
    [InlineData(12, true, true, 2)]
    public void An_exact_ship_copy_keeps_the_earned_deathrattle_without_reusing_its_entity(int attack, bool fermenter, bool golden, int pirates)
    {
        var ship = ShipMinion(golden) with { GrantedMechanics = CardMechanic.Deathrattle };
        var first = Minion(1, 1, cardId: fermenter ? "FIRST" : "BG31_999");
        var theirs = fermenter
            ? Side(first) with
            {
                Extras = [SoulFermenter.Id],
                RemovedByExtras = new Dictionary<string, IReadOnlyList<SimMinion>> { [SoulFermenter.Id] = [ship] },
            }
            : Side(first with { Remembered = [ship] });
        theirs = theirs with { TavernTier = 2 };
        var estimate = Assert.Single(CombatSimulator.ExplainEstimates(theirs, true));
        Assert.Equal((SimInputs.ShipCrew, pirates), (estimate.Input, estimate.Value1));

        // Two 1/1s trade, leaving the returned ship alone. The larger attacker also trades with the ship.
        var copy = Assert.Single(Fight(Side(Minion(1, 1)), theirs).Theirs);
        Assert.Equal((Ship, 0), (copy.CardId, copy.EntityId));
        var result = Fight(Side(Minion(attack, golden ? 5 : 3)), theirs);
        Assert.Single(result.Lines($"summoned their {Ship}"));
        Assert.Equal(-1, result.Outcome);
        Assert.Empty(result.Ours);
        Assert.Equal(pirates, result.Theirs.Count);
        Assert.All(result.Theirs, m => Assert.Contains(PiratePool.Minions, p => p.TechLevel <= 2 && p.CardId == m.CardId));
        Assert.Equal(pirates, result.Lines("they get ").Count);
    }

    [Theory]
    [InlineData(CardMechanic.Deathrattle)]
    [InlineData(CardMechanic.None)]
    public void A_fresh_ship_and_an_exact_copy_of_an_uncrewed_ship_do_not_summon_pirates(CardMechanic granted)
    {
        var ship = ShipMinion() with { GrantedMechanics = granted };
        var empty = ShipMinion() with { Mechanics = CardMechanic.None };
        foreach (var fresh in new[] { ship.RebornCopy(), ship.PlainCopy(), PlayerCards.CopyOf(empty, SoulFermenter.Id) })
        {
            Assert.Equal(0, fresh.EntityId);
            var theirs = Side(fresh) with { TavernTier = 2 };
            Assert.Empty(CombatSimulator.ExplainEstimates(theirs, true));
            var result = Fight(Side(Minion(10, 2)), theirs);
            Assert.Equal(0, result.Outcome);
            Assert.Empty(result.Lines("deathrattle of their "));
            Assert.Empty(result.Lines("summoned their "));
            Assert.Empty(result.Lines("they get "));
        }
    }

    [Fact]
    public void Jungle_king_gives_its_improved_bonus_from_script_data()
    {
        // Their 10/100 kills MAKER (the Stealth King cannot be attacked), whose deathrattle summons a 1/1 Beast. The King's
        // script data 7/5 (its bonus improved by spells this game) makes it 8/6, and it attacks next as that; with no script
        // data the printed +4/+4 (patch 37.2.2; it was +4/+3) makes it 5/5.
        var king = Minion(8, 12, Keyword.Stealth, "BG34_PreMadeChamp_004", Tribe.Beast) with { ScriptData1 = 7, ScriptData2 = 5 };
        var beastMaker = Minion(0, 1, cardId: "MAKER");
        var registry = Effects(typeof(TimewarpedJungleKing), typeof(BeastOnDeath));

        var result = Fight(Side(beastMaker, king), Side(Minion(10, 100, cardId: "E")), false, registry);
        Assert.Contains(result.Log, l => l.StartsWith("our BEAST 8/6 attacks", StringComparison.Ordinal));

        var plain = Fight(Side(beastMaker, king with { ScriptData1 = 0, ScriptData2 = 0 }), Side(Minion(10, 100, cardId: "E")), false, registry);
        Assert.Contains(plain.Log, l => l.StartsWith("our BEAST 5/5 attacks", StringComparison.Ordinal));
    }

    [Fact]
    public void Skitterer_and_scorpid_bonus_comes_from_script_data_three_and_four()
    {
        // Skitterer shows Beetle 2/2 (NUM_1/2) and "+7/+6" (NUM_3/4): its deathrattle gives Beetles +7/+6, then summons the
        // 2/2 Beetle as 9/8.
        var skitterer = Minion(5, 5, cardId: "BG31_809", tribes: Tribe.Beast, mechanics: CardMechanic.Deathrattle)
            with { ScriptData1 = 2, ScriptData2 = 2, ScriptData3 = 7, ScriptData4 = 6 };
        var result = Fight(Side(skitterer), Side(Minion(10, 100, cardId: "E")), false, Effects(typeof(TurquoiseSkitterer)));
        Assert.Single(result.Lines("summoned our " + Tokens.BeetleId + " 9/8"));

        // Without NUM_3/4 the printed +5/+5: 7/7.
        var printed = Fight(Side(skitterer with { ScriptData3 = 0, ScriptData4 = 0 }), Side(Minion(10, 100, cardId: "E")), false, Effects(typeof(TurquoiseSkitterer)));
        Assert.Single(printed.Lines("summoned our " + Tokens.BeetleId + " 7/7"));
    }

    [Fact]
    public void Scorpid_gives_its_shown_bonus_after_each_friendly_attack()
    {
        // Our Beetle 2/2 attacks their 0/50; then the Scorpid's "+3/+2" (NUM_3/4) makes it 5/4.
        var scorpid = Minion(6, 7, cardId: "BG36_209", tribes: Tribe.Beast, mechanics: CardMechanic.Deathrattle) with { ScriptData3 = 3, ScriptData4 = 2 };
        var beetle = Minion(2, 2, cardId: Tokens.BeetleId, tribes: Tribe.Beast);
        var result = Fight(Side(beetle, Minion(0, 9, cardId: "X"), scorpid), Side(Minion(0, 2, cardId: "W")), true, Effects(typeof(RavagingScorpid)));

        Assert.Equal((5, 4), result.Ours.Where(m => m.CardId == Tokens.BeetleId).Select(m => (m.Attack, m.Health)).Single());
    }

    [Fact]
    public void Rallying_cry_triggers_each_rally_an_extra_time()
    {
        // Roadboar ("Rally: Get a Blood Gem") attacks once into the 0/1 wall: one Blood Gem, two with Rallying Cry.
        SimSide Ours() => Side(Minion(4, 4, cardId: "BG20_101", tribes: Tribe.Quilboar, mechanics: CardMechanic.Rally));
        var registry = Effects(typeof(GetOnRally), typeof(RallyingCry));

        Assert.Single(Fight(Ours(), Side(Minion(0, 1, cardId: "W")), true, registry).Lines("we get BG20_GEM"));
        var result = Fight(Ours() with { Extras = ["BG33_Reward_021"] }, Side(Minion(0, 1, cardId: "W")), true, registry);
        Assert.Equal(2, result.Lines("we get BG20_GEM").Count);
    }

    /// <summary>Test-only: "Deathrattle: Summon a 1/1 Beast" (stands in for any Beast summon).</summary>
    [CardEffect("MAKER")]
    private sealed class BeastOnDeath : CombatEffect
    {
        public override void Deathrattle(Fight fight, Unit self) => fight.SummonAt(self, Tokens.Make("BEAST", 1, 1, Tribe.Beast));
    }
}
