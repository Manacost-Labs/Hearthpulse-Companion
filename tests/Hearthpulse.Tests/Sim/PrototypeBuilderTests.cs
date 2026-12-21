using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using Hearthpulse.Core.Battlegrounds.Effects.Player;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// Prototype Builder (BG37_018) and the Ancestral Automaton family (BG_TTN_401, Auto Assembler BG32_172): the "Once you have
/// space each combat" summon (decision R7 of TASK-2026-12-02) and the Automaton count of the game. Their 1/1 kills our 0/1
/// Taunt first; then the Automaton, the only one of ours with Attack, kills it.
/// </summary>
public sealed class PrototypeBuilderTests
{
    private static readonly EffectRegistry Rules = Effects(typeof(PrototypeBuilder), typeof(AncestralAutomaton), typeof(AutoAssembler), typeof(AutoAssemblerGolden));

    private static SimMinion Builder(Keyword keywords = Keyword.None, int health = 50) =>
        Minion(0, health, keywords, PrototypeBuilder.Id, Tribe.Mech);

    private static SimMinion Filler(string id) => Minion(0, 50, cardId: id);

    /// <summary>A full board: the Taunt 0/1 that dies first, the given minions, then fillers up to seven.</summary>
    private static SimSide Full(params SimMinion[] minions) =>
        Side([Minion(0, 1, Keyword.Taunt, "V"), .. minions, .. Enumerable.Range(0, 6 - minions.Length).Select(i => Filler("F" + i))]);

    [Fact]
    public void The_owed_automaton_comes_once_right_of_the_builder_with_its_bonus_keywords()
    {
        // Power.log 2026-12-02 L1226743: the Builder at 5, the Automaton at 6 after a death left room.
        var result = Fight(Full(Builder(Keyword.Reborn | Keyword.Windfury)), Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        Assert.Equal(["summoned our BG_TTN_401 3/4 at 1"], result.Lines("summoned our BG_TTN_401"));
        var automaton = Assert.Single(result.Ours, m => m.CardId == AncestralAutomaton.Id);
        Assert.True(automaton.Reborn);
        Assert.Equal(2, automaton.AttacksPerTurn);
        Assert.False(automaton.Taunt);
    }

    [Fact]
    public void A_builder_that_dies_before_the_first_opening_leaves_no_summon()
    {
        var ours = Side([Builder(Keyword.Taunt | Keyword.Venomous, health: 1), .. Enumerable.Range(0, 6).Select(i => Filler("F" + i))]);

        var result = Fight(ours, Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        Assert.Empty(result.Lines("summoned our BG_TTN_401"));
        Assert.Equal(-1, result.Outcome);
    }

    [Fact]
    public void A_living_rightmost_builder_summons_on_its_right_and_gives_its_current_keywords()
    {
        var ours = Full([.. Enumerable.Range(0, 5).Select(i => Filler("F" + i)), Builder(Keyword.Taunt | Keyword.Venomous)]);
        var result = Fight(ours, Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        Assert.Equal(["summoned our BG_TTN_401 3/4 at 6"], result.Lines("summoned our BG_TTN_401"));
        var automaton = Assert.Single(result.Ours, m => m.CardId == AncestralAutomaton.Id);
        Assert.True(automaton.Taunt);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(51, true)]
    public void The_second_builder_must_survive_until_there_is_room_for_its_automaton(int health, bool survives)
    {
        // 20.12 #2/9. A first cleave opens one slot for the golden Builder. The next hits its
        // Automaton between the Builders. Only a surviving second Builder can now summon.
        var first = Minion(1, 1, Keyword.Taunt | Keyword.DivineShield, PrototypeBuilder.Id, Tribe.Mech, golden: true);
        var old = Minion(3, 4, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech);
        var ours = Side(first, old, Builder(health: health), Filler("A"), Filler("B"), Filler("C"), Filler("D"));
        var result = Fight(ours, Side(Minion(50, 2, Keyword.Windfury, "BG26_817")), false, EffectRegistry.Default, 1, 1);

        Assert.Equal(2, result.Lines("their BG26_817 ").Count(l => l.Contains(" attacks ", StringComparison.Ordinal)));
        Assert.Single(result.Lines("summoned our BG_TTN_401(G) "));
        Assert.Equal(survives ? 1 : 0, result.Lines("summoned our BG_TTN_401 ").Count);
        Assert.Equal(survives, result.Ours.Any(m => m.CardId == PrototypeBuilder.Id));
        Assert.Equal(survives, result.Ours.Any(m => m.CardId == AncestralAutomaton.Id));
    }

    [Theory]
    [InlineData(true, "M")]
    [InlineData(false, AncestralAutomaton.Id)]
    public void A_living_builder_keeps_its_place_in_line_with_other_pending_summons(bool foragerFirst, string expected)
    {
        var forager = Minion(0, 50, cardId: "BG27_556");
        var ours = (foragerFirst ? Full(forager, Builder()) : Full(Builder(), forager)) with
        {
            Hand = [Minion(1, 5, cardId: "M", tribes: Tribe.Murloc)],
        };
        var result = Fight(ours, Side(Minion(1, 1, cardId: "E")), oursFirst: false);

        Assert.Single(result.Lines("summoned our "));
        Assert.Equal(expected, result.Ours[1].CardId);
    }

    [Fact]
    public void Nothing_is_owed_when_the_builders_automaton_is_on_the_captured_board_or_there_was_room()
    {
        var captured = Minion(3, 4, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech) with { CreatorCardId = PrototypeBuilder.Id };
        var withCopy = Fight(Full(Builder(), captured), Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);
        var room = Fight(Side(Minion(0, 1, Keyword.Taunt, "V"), Builder(), Filler("F0")), Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        Assert.Empty(withCopy.Lines("summoned"));
        Assert.Empty(room.Lines("summoned"));
    }

    [Fact]
    public void An_automaton_counts_the_ones_summoned_before_and_the_others_grow()
    {
        // The player enchantment counts 2 Automatons this game: the new one is 3/4 + 2 x 4/2 = 11/8 (+4/+2 a step since patch 37.2.2; it was +3/+2), and the captured one
        // (shown 9/8 already) gets +4/+2 when it arrives (Power.log 2026-12-02 L1226743, before 37.2.2: 3/4 then 6/6 at a count of 1, and
        // another Automaton 5/5 to 8/7).
        var other = Minion(9, 8, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech);
        var ours = Full(Builder(), other) with
        {
            PlayerEnchantments = [new SimEnchantment(AncestralAutomaton.CountEnchantment) { ScriptData1 = 2 }],
        };

        var result = Fight(ours, Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        // The summon line shows the printed 3/4; the bonus (BG_TTN_401e) lands as it arrives.
        Assert.Equal(["summoned our BG_TTN_401 3/4 at 1"], result.Lines("summoned our BG_TTN_401"));
        Assert.Contains(result.Ours, m => m.CardId == AncestralAutomaton.Id && m.CreatorCardId == PrototypeBuilder.Id && (m.Attack, m.MaxHealth) == (11, 8));
        Assert.Contains(result.Ours, m => m.CardId == AncestralAutomaton.Id && (m.Attack, m.MaxHealth) == (13, 10));
    }

    [Fact]
    public void The_opponents_count_comes_from_the_automatons_it_shows()
    {
        // Their player enchantment is never captured; their Automaton shows BG_TTN_401e at +8 (+4 a step, two others): three summoned.
        var shown = Minion(9, 8, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech) with
        {
            EnchantmentValues = [new SimEnchantment(AncestralAutomaton.BonusEnchantment) { ScriptData1 = 8 }],
        };
        var theirs = Full(Builder(), shown);

        var result = Fight(Side(Minion(1, 1, cardId: "E")), theirs, oursFirst: true, Rules);

        Assert.Contains(result.Theirs, m => m.CardId == AncestralAutomaton.Id && m.CreatorCardId == PrototypeBuilder.Id && (m.Attack, m.MaxHealth) == (15, 10));
    }

    [Fact]
    public void A_reborn_builder_has_its_own_summon_and_grants_only_its_current_keywords()
    {
        // 05.12 14:36 #9 and 08.12 20:10 #9. The original Builder already made an Automaton.
        // Its Reborn copy now has room for a second one and no longer has Reborn to give.
        var old = Minion(0, 4, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech) with { CreatorCardId = PrototypeBuilder.Id };
        var builder = Minion(1, 1, Keyword.Taunt | Keyword.Reborn, PrototypeBuilder.Id, Tribe.Mech);
        var result = Fight(Side(builder, old), Side(Minion(1, 4, cardId: "E")), false, Rules);

        Assert.Equal("summoned our BG_TTN_401 3/4 at 1", Assert.Single(result.Lines("summoned")));
        var fresh = Assert.Single(result.Ours, m => m.CardId == AncestralAutomaton.Id && m.Taunt);
        Assert.False(fresh.Reborn);
    }

    [Fact]
    public void A_reborn_builder_that_never_had_room_does_not_leave_a_summon_after_its_death()
    {
        var old = Minion(0, 4, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech) with { CreatorCardId = PrototypeBuilder.Id };
        var ours = Side([Builder(Keyword.Reborn | Keyword.Taunt, 1), old, .. Enumerable.Range(0, 5).Select(i => Filler("F" + i))]);
        var result = Fight(ours, Side(Minion(50, 3, cardId: "E")), false, Rules);
        Assert.Single(result.Lines("reborn our BG37_018"));
        Assert.Empty(result.Lines("summoned our BG_TTN_401"));
    }

    [Fact]
    public void An_intervening_summon_trigger_refreshes_the_automaton_bonus_before_the_next_attack()
    {
        // 14.12 22:05 #4/15, events 136–142. The opposing Slamma opens a trigger before the target pick.
        var old = Minion(8, 8, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech);
        var result = Fight(Full(old, Builder()), Side(Minion(1, 12, cardId: "BG26_802")), false,
            Effects(typeof(PrototypeBuilder), typeof(AncestralAutomaton), typeof(BananaSlamma)));
        Assert.Contains("our BG_TTN_401 12/10 attacks their BG26_802 1/12", result.Log);
    }

    [Fact]
    public void A_builder_token_has_its_full_bonus_before_the_old_automaton_grows_on_the_next_attack()
    {
        // 08.12 21:43 #8. The Builder's 9/8 is on the board when the old 10/14 attacks.
        // The latter only reaches 13/16 between the declaration and damage.
        var other = Minion(10, 14, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech) with
        {
            EnchantmentValues = [new SimEnchantment(AncestralAutomaton.BonusEnchantment) { ScriptData1 = 3, ScriptData2 = 2 }],
        };
        var result = Fight(Full(other, Builder()), Side(Minion(1, 13, cardId: "E")), false, Rules);
        Assert.Contains("our BG_TTN_401 10/14 attacks their E 1/13", result.Log);
        Assert.Contains("their E 1/0 takes 13 from our BG_TTN_401 13/16", result.Log);
        Assert.Contains(result.Ours, m => m.CreatorCardId == PrototypeBuilder.Id && (m.Attack, m.Health) == (9, 8));
    }

    [Fact]
    public void Reanimation_updates_only_the_missing_automaton_bonus_then_counts_the_copy_on_the_next_attack()
    {
        // 15.12 12:24 #4/12. The removed 301/188 already shows +232/+116. The original board's 246/121
        // shows +240/+120. The copy appears as 309/192. Both get another +8/+4 after the attack is declared.
        const string power = "BG25_HERO_103p";
        static SimMinion Golden(int attack, int health, int shown) =>
            Minion(attack, health, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech, golden: true) with
            {
                EnchantmentValues = [new SimEnchantment(AncestralAutomaton.BonusEnchantment) { ScriptData1 = shown, ScriptData2 = shown / 2 }],
            };
        var ours = Full(Golden(246, 121, 240)) with
        {
            Extras = [power],
            RemovedByExtras = new Dictionary<string, IReadOnlyList<SimMinion>> { [power] = [Golden(301, 188, 232)] },
        };
        var fight = Fight(ours, Side(Minion(1, 200, cardId: "E")), false, Effects(typeof(RapidReanimation), typeof(AncestralAutomaton)));
        Assert.Contains("our BG_TTN_401(G) 246/121 attacks their E 1/200", fight.Log);
        Assert.Contains("their E 1/-54 takes 254 from our BG_TTN_401(G) 254/125", fight.Log);
        Assert.Contains(fight.Ours, m => m.CardId == AncestralAutomaton.Id && (m.Attack, m.Health) == (317, 196));
    }

    [Theory]
    [InlineData(true, 46, 26)]
    [InlineData(false, 43, 24)]
    public void A_removed_copy_without_recorded_enchantments_keeps_the_bonus_in_its_stats(bool rebornOnBoard, int attack, int health)
    {
        // 07.12 23:00 #8. At capture the late copy already shows all but its Start of Combat Reborn.
        // Both that Reborn and the copy itself count once. With no visible Reborn, only the latter is known.
        var old = Minion(24, 15, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech) with
        {
            CreatorCardId = rebornOnBoard ? AncestralAutomaton.Id : string.Empty,
            EnchantmentValues = [new SimEnchantment(AncestralAutomaton.BonusEnchantment) { ScriptData1 = 21, ScriptData2 = 14 }],
        };
        var removed = Minion(40, 22, Keyword.Taunt | Keyword.Reborn, AncestralAutomaton.Id, Tribe.Mech);
        var side = Full(old) with
        {
            Extras = [RapidReanimation.Id],
            RemovedByExtras = new Dictionary<string, IReadOnlyList<SimMinion>> { [RapidReanimation.Id] = [removed] },
        };
        var result = Fight(side, Side(Minion(1, 1, cardId: "E")), false, Effects(typeof(RapidReanimation), typeof(AncestralAutomaton)));
        Assert.Contains(result.Ours, m => m.CreatorCardId == RapidReanimation.Id && (m.Attack, m.Health) == (attack, health));
    }

    [Theory]
    [InlineData(9, 6, 15, 12)]
    [InlineData(12, 6, 19, 12)]
    public void An_automaton_uses_the_step_shown_by_the_captured_enchantment(int attack, int health, int expectedAttack, int expectedHealth)
    {
        // Three others on the enchantment, four before the Builder's token. The same +2 Health per summon
        // distinguishes pre-37.2.2's +3 Attack from the current +4 without using dates or the result of the fight.
        var captured = Minion(0, 10, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech) with
        {
            EnchantmentValues = [new SimEnchantment(AncestralAutomaton.BonusEnchantment) { ScriptData1 = attack, ScriptData2 = health }],
        };
        var fight = Fight(Full(Builder(Keyword.DivineShield), captured), Side(Minion(1, 1, cardId: "E")), false, Rules);
        Assert.Contains(fight.Ours, m => m.CardId == AncestralAutomaton.Id && (m.Attack, m.Health) == (expectedAttack, expectedHealth));
    }

    [Fact]
    public void A_reborn_automaton_gets_the_bonus_for_the_ones_summoned_before_it()
    {
        // Power.log 2026-12-15 g5 L1501833 (patch 37.2.2): a Reborn copy comes back 3/4 at 1 Health and gets BG_TTN_401e
        // +8/+4 at a count of 2, fighting as 11/5.
        var automaton = Minion(3, 4, Keyword.Reborn, AncestralAutomaton.Id, Tribe.Mech) with { Attack = 11, Health = 8, MaxHealth = 8 };
        var ours = Side(automaton) with
        {
            PlayerEnchantments = [new SimEnchantment(AncestralAutomaton.CountEnchantment) { ScriptData1 = 2 }],
        };

        var result = Fight(ours, Side(Minion(20, 100, cardId: "E")), oursFirst: true, Rules);

        Assert.Equal(["reborn our BG_TTN_401 3/1 at 0"], result.Lines("reborn our BG_TTN_401"));
        Assert.Contains(result.Log, l => l.StartsWith("their E 20/89 attacks our BG_TTN_401 11/5", StringComparison.Ordinal));
    }

    [Fact]
    public void A_golden_automaton_gets_the_golden_step()
    {
        // Golden: +8/+4 for each one summoned before it (a count of 1: 6/8 + 8/4).
        var ours = Full(Minion(0, 50, cardId: PrototypeBuilder.Id, tribes: Tribe.Mech, golden: true)) with
        {
            PlayerEnchantments = [new SimEnchantment(AncestralAutomaton.CountEnchantment) { ScriptData1 = 1 }],
        };

        var result = Fight(ours, Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        Assert.Contains(result.Ours, m => m.CardId == AncestralAutomaton.Id && m.Golden && (m.Attack, m.MaxHealth) == (14, 12));
    }

    [Fact]
    public void A_golden_builder_summons_a_golden_automaton()
    {
        var result = Fight(Full(Minion(0, 50, cardId: PrototypeBuilder.Id, tribes: Tribe.Mech, golden: true)), Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        Assert.Equal(["summoned our BG_TTN_401(G) 6/8 at 1"], result.Lines("summoned our BG_TTN_401"));
    }

    [Fact]
    public void The_opponents_automaton_summoners_are_missing_input_while_their_count_is_hidden()
    {
        // Review m2: the opponent's count is their player enchantment, never captured. Without one of their Automatons showing
        // it, their Builder and Auto Assembler (also as a Magnetic enchantment) are "not simulated" with missing_input; with
        // one showing it they are simulated. Our own side reads the enchantment, and its absence means none summoned yet.
        var hidden = Side(Builder(), Minion(0, 1, cardId: AutoAssembler.Id, tribes: Tribe.Mech), Minion(0, 1, cardId: "HOST") with { Enchantments = ["BG32_172e"] },
                          Minion(0, 1, cardId: "HOST2") with { Enchantments = ["BG32_172_Ge"] });
        var shown = hidden with
        {
            Minions = [.. hidden.Minions, Minion(6, 6, cardId: AncestralAutomaton.Id, tribes: Tribe.Mech) with
            {
                EnchantmentValues = [new SimEnchantment(AncestralAutomaton.BonusEnchantment) { ScriptData1 = 3 }],
            }],
        };

        var theirs = CombatSimulator.Explain(hidden, isOpponent: true, Rules);
        Assert.Equal(4, theirs.Count);
        Assert.All(theirs, item => Assert.Equal(UnsimulatedReason.MissingInput, item.Reason));
        Assert.Empty(CombatSimulator.Explain(shown, isOpponent: true, Rules));
        Assert.Empty(CombatSimulator.Explain(hidden, isOpponent: false, Rules));
        Assert.Equal(4, CombatSimulator.Run(Side(Minion(1, 1)), hidden, true, new SimOptions { Runs = 10, Effects = Rules }).Unsimulated);
    }

    [Fact]
    public void The_opponents_automaton_portrait_is_missing_input_while_their_count_is_hidden()
    {
        // QA Q8: the trinket goes the same way as the minions: their Portrait without a visible count is missing_input.
        var registry = Effects(typeof(AutomatonPortrait), typeof(AncestralAutomaton));
        var portrait = Side(Minion(1, 1)) with { Extras = ["BG30_MagicItem_303"] };

        var theirs = Assert.Single(CombatSimulator.Explain(portrait, isOpponent: true, registry));
        Assert.Equal((UnsimulatedReason.MissingInput, true), (theirs.Reason, theirs.Extra));
        Assert.Empty(CombatSimulator.Explain(portrait, isOpponent: false, registry));
    }

    [Fact]
    public void Auto_assembler_summons_an_automaton_in_its_slot_golden_and_magnetized_too()
    {
        // Their 1/1 kills the Taunt Assembler 0/1 first: the Automaton takes its slot.
        static FightResult Run(SimMinion assembler) =>
            Fight(Side(assembler, Filler("F0")), Side(Minion(1, 1, cardId: "E")), oursFirst: false, Rules);

        var plain = Run(Minion(0, 1, Keyword.Taunt, AutoAssembler.Id, Tribe.Mech, mechanics: CardMechanic.Deathrattle));
        var golden = Run(Minion(0, 1, Keyword.Taunt, AutoAssembler.Id, Tribe.Mech, golden: true, mechanics: CardMechanic.Deathrattle));
        var magnetized = Run(Minion(0, 1, Keyword.Taunt, "HOST", Tribe.Mech) with { Enchantments = ["BG32_172e"] });
        var magnetizedGolden = Run(Minion(0, 1, Keyword.Taunt, "HOST", Tribe.Mech) with { Enchantments = ["BG32_172_Ge"] });

        Assert.Equal(["summoned our BG_TTN_401 3/4 at 0"], plain.Lines("summoned"));
        Assert.Equal(["summoned our BG_TTN_401(G) 6/8 at 0"], golden.Lines("summoned"));
        Assert.Equal(["summoned our BG_TTN_401 3/4 at 0"], magnetized.Lines("summoned"));
        Assert.Equal(["summoned our BG_TTN_401(G) 6/8 at 0"], magnetizedGolden.Lines("summoned"));
    }
}
