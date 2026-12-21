using System.Text;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// Board capture from Power.log lines (synthetic, in the format of the real log): when it happens and what the
/// simulator is given. The start-of-combat structure is inferred and not yet checked against a real log.
/// </summary>
public sealed class CaptureTests
{
    private const int Me = 5;
    private const int Them = 13;

    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream(Encoding.UTF8.GetBytes("""
        [
          {"id":"BG36_207","dbfId":1001,"name":"Wolf Pup","type":"MINION","attack":3,"health":6,"races":["BEAST"],"mechanics":["BACON_RALLY"],"techLevel":3,"isBattlegroundsPoolMinion":true,"battlegroundsPremiumDbfId":1002,"text":"<b>Rally:</b> Give your other minions +4/+1."},
          {"id":"BG36_207_G","dbfId":1002,"name":"Wolf Pup","type":"MINION","attack":6,"health":12,"races":["BEAST"],"mechanics":["BACON_RALLY"],"techLevel":3,"battlegroundsNormalDbfId":1001,"text":"<b>Rally:</b> Give your other minions +8/+2."},
          {"id":"BG36_854","dbfId":1003,"name":"Rescue Bot","type":"MINION","attack":2,"health":1,"races":["MECHANICAL"],"mechanics":["DEATHRATTLE","TAUNT"],"techLevel":2,"isBattlegroundsPoolMinion":true,"text":"<b>Taunt</b> <b>Deathrattle:</b> Get a Repair Job."},
          {"id":"BG32_236","dbfId":1004,"name":"Aureate Laureate","type":"MINION","attack":2,"health":2,"races":["PIRATE"],"mechanics":["DIVINE_SHIELD"],"techLevel":1,"isBattlegroundsPoolMinion":true,"text":"<b>Divine Shield</b>"},
          {"id":"BG25_001","dbfId":1005,"name":"Risen Rider","type":"MINION","attack":2,"health":1,"races":["UNDEAD"],"mechanics":["REBORN","TAUNT"],"techLevel":1,"isBattlegroundsPoolMinion":true,"text":"<b>Taunt</b> <b>Reborn</b>"},
          {"id":"BG37_005","dbfId":1006,"name":"Hardy Felhound","type":"MINION","attack":1,"health":4,"races":["DEMON"],"techLevel":1,"isBattlegroundsPoolMinion":true,"text":"<b>Resilient</b>"},
          {"id":"BG37_176","dbfId":1007,"name":"Timewarped Hardlight","type":"MINION","attack":7,"health":7,"races":["MECHANICAL"],"techLevel":5,"text":"<b><b>Divine Shield</b>.</b> After a friendly <b>Divine Shield</b> prevents damage, gain that much Attack."},
          {"id":"BG26_149","dbfId":98713,"name":"Polarizing Beatboxer","type":"MINION","attack":5,"health":10,"races":["MECHANICAL"],"techLevel":7,"mechanics":["TRIGGER_VISUAL"],"text":"Whenever you Magnetize to a different minion, it also Magnetizes to this."}
        ]
        """)));

    [Fact]
    public void Beatboxers_unexplained_magnetic_deathrattle_is_an_estimate_and_still_flagged_as_incomplete()
    {
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG36_207", Me, 1, 3, 6)
            .Minion(40, "BG26_149", Them, 1, 1, 1, ("DEATHRATTLE", "1"), ("3670", "9"))
            .Entity(41, "BG26_149e", Them, "PLAY", "ENCHANTMENT", ("ATTACHED", "40"), ("MAGNETIC", "1"))
            .CombatStarts()
            .Block("ATTACK", Ref(30, "Wolf Pup", "BG36_207", Me));
        var (_, tracker) = log.Replay(Cards);
        var side = tracker.LastCapture!.Theirs;
        var beatboxer = Assert.Single(side.Minions);
        Assert.True(beatboxer.HasUnsimulatedEffect);
        Assert.NotEmpty(CombatSimulator.Explain(side, isOpponent: true));
        Assert.Equal(["BG26_149e"], beatboxer.Enchantments);
        Assert.Contains(side.Estimates, e => e.Input == SimInputs.MagneticDeathrattle && e.Value1 == 1);
        Assert.Null(beatboxer.RebornCopy().EstimatedDeathrattle);
        Assert.Single(SimTestKit.Fight(tracker.LastCapture.Ours, side).Lines("summoned their BG_TTN_401 "));
    }

    [Theory]
    [InlineData("BG32_172e", "6", "4", "4", 2)]
    [InlineData("BG32_172_Ge", "6", "8", "8", 2)]
    [InlineData("BG32_172e", "5", "4", "4", 1)]
    [InlineData("BG32_172e", "6", "4", "6", 1)]
    [InlineData("BG32_172e", "0", "4", "4", 1)]
    public void A_merged_assembler_needs_both_visible_stats_and_the_matching_number_of_magnetizations(
        string id, string count, string attack, string health, int expected)
    {
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG36_207", Me, 1, 3, 6)
            .Minion(40, "BG37_176", Them, 1, 1, 1, ("DEATHRATTLE", "1"), ("3670", count))
            .Entity(41, id, Them, "PLAY", "ENCHANTMENT", ("ATTACHED", "40"), ("MAGNETIC", "1"),
                ("TAG_SCRIPT_DATA_NUM_1", attack), ("TAG_SCRIPT_DATA_NUM_2", health))
            .Entity(42, "BG26_147e", Them, "PLAY", "ENCHANTMENT", ("ATTACHED", "40"), ("MAGNETIC", "1"), ("TAG_SCRIPT_DATA_NUM_1", "3"))
            .Entity(43, "BG_BOT_911e", Them, "PLAY", "ENCHANTMENT", ("ATTACHED", "40"), ("MAGNETIC", "1"))
            .CombatStarts()
            .Block("ATTACK", Ref(30, "Wolf Pup", "BG36_207", Me));
        var (_, tracker) = log.Replay(Cards);
        var capture = tracker.LastCapture!;
        var host = Assert.Single(capture.Theirs.Minions);
        Assert.Single(host.EnchantmentValues, e => e.CardId == id);
        Assert.Equal(expected, host.Enchantments.Count(e => e == id));
        Assert.Equal(expected, SimTestKit.Fight(capture.Ours, capture.Theirs).Lines("summoned their BG_TTN_401").Count);
        Assert.Contains(CombatSimulator.Explain(capture.Theirs, isOpponent: true), item => item.Reason == UnsimulatedReason.MissingInput);
    }

    [Fact]
    public void Start_of_combat_attacks_do_not_capture_the_board()
    {
        var log = new PowerLog()
            .BattlegroundsGame()
            .Entity(20, "TB_BaconShop_HP_069", Me, "PLAY", "HERO_POWER")
            .Minion(30, "BG25_001", Me, 1, 4, 4)
            .Minion(40, "BG36_854", Them, 1, 2, 1)
            .Minion(41, "BG32_236", Them, 2, 3, 3)
            .CombatStarts()
            // Illidan's Wingmen: our minion attacks immediately, inside the hero power's TRIGGER block.
            .Block("TRIGGER", Ref(20, "Wingmen", "TB_BaconShop_HP_069", Me))
            .Block("ATTACK", Ref(30, "Risen Rider", "BG25_001", Me))
            .Tag(Ref(40, "Rescue Bot", "BG36_854", Them), "DAMAGE", "4")
            .Tag(Ref(30, "Risen Rider", "BG25_001", Me), "DAMAGE", "2")
            .Tag(Ref(40, "Rescue Bot", "BG36_854", Them), "ZONE", "GRAVEYARD")
            .End()
            .End()
            // The first regular attack: theirs.
            .Block("ATTACK", Ref(41, "Aureate Laureate", "BG32_236", Them));

        var (_, tracker) = log.Replay(Cards);

        var capture = tracker.LastCapture!;
        Assert.False(capture.OursFirst);
        Assert.Equal(41, capture.FirstAttackerEntityId);
        var ours = Assert.Single(capture.Ours.Minions);
        Assert.Equal((4, 2), (ours.Attack, ours.Health));
        Assert.Equal("BG32_236", Assert.Single(capture.Theirs.Minions).CardId);
        Assert.Contains("TB_BaconShop_HP_069", capture.Ours.Extras);
        Assert.Equal("TB_BaconShop_HP_069", capture.Ours.HeroPowerCardId);
    }

    [Fact]
    public void Minions_removed_by_a_start_of_combat_trigger_are_remembered_by_its_source()
    {
        // A Stitched Salvager-style start-of-combat destroy: the minion to its left leaves the board inside its TRIGGER block.
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG25_001", Me, 1, 7, 3, ("TAUNT", "1"))
            .Minion(31, "BG31_999", Me, 2, 16, 4)
            .Minion(40, "BG36_854", Them, 1, 2, 1)
            .CombatStarts()
            .Block("TRIGGER", Ref(31, "Stitched Salvager", "BG31_999", Me))
            .Tag(Ref(30, "Risen Rider", "BG25_001", Me), "ZONE", "GRAVEYARD")
            .End()
            .Block("ATTACK", Ref(31, "Stitched Salvager", "BG31_999", Me));

        var (_, tracker) = log.Replay(Cards);

        var salvager = Assert.Single(tracker.LastCapture!.Ours.Minions);
        var copy = Assert.Single(salvager.Remembered);
        Assert.Equal(("BG25_001", 7, 3, true), (copy.CardId, copy.Attack, copy.Health, copy.Taunt));
    }

    [Fact]
    public void A_minion_removed_at_start_of_combat_is_remembered_with_its_enchantments()
    {
        // Power.log 2026-12-16 22:43: the Salvager destroys Wintergrasp Ghoul #8431 (Unholy Ritual BG37_900e attached); the
        // enchantments leave play after the minion (L148904..L148919), and the deathrattle's exact copy has them again.
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG34_694", Me, 1, 9, 4)
            .Entity(35, "BG37_900e", Me, "PLAY", "ENCHANTMENT", ("ATTACHED", "30"))
            .Minion(31, "BG31_999", Me, 2, 16, 4)
            .Minion(40, "BG36_854", Them, 1, 2, 1)
            .CombatStarts()
            .Block("TRIGGER", Ref(31, "Stitched Salvager", "BG31_999", Me))
            .Tag(Ref(30, "Wintergrasp Ghoul", "BG34_694", Me), "ZONE", "GRAVEYARD")
            .Tag("35", "ZONE", "REMOVEDFROMGAME")
            .End()
            .Block("ATTACK", Ref(31, "Stitched Salvager", "BG31_999", Me));

        var (_, tracker) = log.Replay(Cards);

        var copy = Assert.Single(Assert.Single(tracker.LastCapture!.Ours.Minions).Remembered);
        Assert.Equal(["BG37_900e"], copy.Enchantments);
    }

    [Fact]
    public void A_tavern_block_left_open_does_not_hide_the_first_regular_attack()
    {
        // Real logs leave tavern PLAY blocks (and what they opened) without BLOCK_END (package P1, 15.11: 61 missing).
        // A minion's TRIGGER still open from the tavern is not around the combat's attacks: the first one captures.
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG25_001", Me, 1, 4, 4)
            .Minion(40, "BG36_854", Them, 1, 2, 1)
            .Block("PLAY", Ref(30, "Risen Rider", "BG25_001", Me))
            .Block("TRIGGER", Ref(30, "Risen Rider", "BG25_001", Me))
            .CombatStarts()
            .Block("ATTACK", Ref(40, "Rescue Bot", "BG36_854", Them));

        var (_, tracker) = log.Replay(Cards);

        var capture = tracker.LastCapture!;
        Assert.False(capture.OursFirst);
        Assert.Equal(40, capture.FirstAttackerEntityId);
    }

    [Fact]
    public void Attacks_inside_game_level_blocks_still_capture()
    {
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG25_001", Me, 1, 4, 4)
            .Minion(40, "BG36_854", Them, 1, 2, 1)
            .CombatStarts()
            .Block("TRIGGER", "GameEntity")
            .Block("ATTACK", Ref(40, "Rescue Bot", "BG36_854", Them));

        var (_, tracker) = log.Replay(Cards);

        var capture = tracker.LastCapture!;
        Assert.False(capture.OursFirst);
        Assert.Equal(40, capture.FirstAttackerEntityId);
        Assert.Single(capture.Ours.Minions);
    }

    [Fact]
    public void Captured_minions_carry_card_data_and_only_unsimulated_effects_count()
    {
        var log = new PowerLog()
            .BattlegroundsGame()
            // Golden Wolf Pup (Rally; no effect in the empty registry used below), buffed.
            .Minion(30, "BG36_207_G", Me, 1, 9, 14, ("PREMIUM", "1"), ("CARDRACE", "BEAST"))
            // Rescue Bot: its deathrattle only gives a card, so it is not "not simulated" any more.
            .Minion(31, "BG36_854", Me, 2, 2, 1, ("TAUNT", "1"), ("DEATHRATTLE", "1"), ("CARDRACE", "MECHANICAL"))
            // Aureate Laureate with a deathrattle granted by an enchantment.
            .Minion(40, "BG32_236", Them, 1, 5, 5, ("DEATHRATTLE", "1"), ("DIVINE_SHIELD", "1"), ("TAUNT", "1"))
            .Entity(50, "BG_TEST_DR_e", Them, "PLAY", "ENCHANTMENT", ("ATTACHED", "40"))
            // A minion in our hand (ours is visible to us; theirs never is).
            .Entity(60, "BG25_001", Me, "HAND", "MINION", ("ATK", "2"), ("HEALTH", "1"))
            .CombatStarts()
            .Block("ATTACK", Ref(30, "Wolf Pup", "BG36_207_G", Me));

        // No registered effects, so the outcome does not depend on which cards Hearthpulse.Core implements.
        var (_, tracker) = log.Replay(Cards, EffectRegistry.Empty);
        var capture = tracker.LastCapture!;

        var pup = capture.Ours.Minions[0];
        Assert.Equal("BG36_207", pup.CardId);
        Assert.True(pup.Golden);
        Assert.Equal(Tribe.Beast, pup.Tribes);
        Assert.Equal(6, pup.RebornAttack);
        Assert.Equal(CardMechanic.Rally, pup.Mechanics & CardMechanic.Rally);
        Assert.True(pup.HasUnsimulatedEffect);

        var bot = capture.Ours.Minions[1];
        Assert.False(bot.HasUnsimulatedEffect);
        Assert.Equal(Keyword.Taunt, bot.BaseKeywords);
        Assert.Equal(Tribe.Mech, bot.Tribes);

        var laureate = Assert.Single(capture.Theirs.Minions);
        Assert.Equal(["BG_TEST_DR_e"], laureate.Enchantments);
        Assert.True(laureate.HasUnsimulatedEffect);
        // Reborn would bring back the printed card: Divine Shield, not the Taunt it was given.
        Assert.Equal(Keyword.DivineShield, laureate.BaseKeywords);

        Assert.Equal("BG25_001", Assert.Single(capture.Ours.Hand).CardId);
        Assert.Empty(capture.Theirs.Hand);
        Assert.Equal(2, tracker.BuildView(log.State!).CombatOdds!.Unsimulated);
    }

    [Fact]
    public void Registered_effects_turn_the_flag_off()
    {
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG36_207", Me, 1, 3, 6)
            .Minion(40, "BG32_236", Them, 1, 5, 5, ("DEATHRATTLE", "1"))
            .Entity(50, "BG_TEST_DR_e", Them, "PLAY", "ENCHANTMENT", ("ATTACHED", "40"))
            .CombatStarts()
            .Block("ATTACK", Ref(30, "Wolf Pup", "BG36_207", Me));

        var (game, tracker) = log.Replay(Cards, EffectRegistry.FromTypes(typeof(WolfPupStub), typeof(GrantedDeathrattleStub)));

        Assert.All(tracker.LastCapture!.Ours.Minions.Concat(tracker.LastCapture.Theirs.Minions), m => Assert.False(m.HasUnsimulatedEffect));
        Assert.Equal(0, tracker.BuildView(game).CombatOdds!.Unsimulated);
    }

    [Fact]
    public void Player_card_values_reach_the_side_and_the_opponents_is_estimated()
    {
        // Fang Anklet on both sides with its value in the trinket's tags: ours is read (only the effect tags), theirs is
        // not (whether the client shows it is not established): their anklet plays its printed number as an estimate
        // (E3 with sim-inputs), not missing_input.
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG36_207", Me, 1, 3, 6)
            .Minion(40, "BG36_207", Them, 1, 3, 6)
            .Entity(70, "BG35_MagicItem_701", Me, "PLAY", "BATTLEGROUND_TRINKET", ("TAG_SCRIPT_DATA_NUM_1", "2"), ("TAG_SCRIPT_DATA_NUM_4", "43"))
            .Entity(71, "BG35_MagicItem_701", Them, "PLAY", "BATTLEGROUND_TRINKET", ("TAG_SCRIPT_DATA_NUM_1", "5"))
            .CombatStarts()
            .Block("ATTACK", Ref(30, "Wolf Pup", "BG36_207", Me));

        var (game, tracker) = log.Replay(Cards);
        var capture = tracker.LastCapture!;

        Assert.Equal(2, capture.Ours.ExtraTag("BG35_MagicItem_701", "TAG_SCRIPT_DATA_NUM_1"));
        Assert.Null(capture.Ours.ExtraTag("BG35_MagicItem_701", "TAG_SCRIPT_DATA_NUM_4"));
        Assert.Null(capture.Ours.ExtraTag("BG35_MagicItem_701", "CONTROLLER"));
        Assert.Empty(capture.Theirs.ExtraTags);
        Assert.Empty(CombatSimulator.Explain(capture.Ours, isOpponent: false));
        Assert.Null(capture.Theirs.ExtraTag("BG35_MagicItem_701", "TAG_SCRIPT_DATA_NUM_1"));
        Assert.Empty(CombatSimulator.Explain(capture.Theirs, isOpponent: true));
        var estimate = Assert.Single(CombatSimulator.ExplainEstimates(capture.Theirs, isOpponent: true));
        Assert.Equal(SimInputs.TrinketValue, estimate.Input);
        Assert.StartsWith("BG35_MagicItem_701:", estimate.Basis, StringComparison.Ordinal);
        Assert.Equal(0, tracker.BuildView(game).CombatOdds!.Unsimulated);
    }

    [Fact]
    public void Resilient_is_captured_on_both_sides_and_a_reborn_copy_keeps_only_the_printed_one()
    {
        // Patch 37.2: KEYWORD_RESILIENT on board minions (Power.log 2026-12-02, first at L276887). HearthstoneJSON 258741 gives
        // Hardy Felhound no RESILIENT mechanic (as above): the printed keyword comes from Traits.PrintsResilient. The Risen
        // Rider gained it, so its reborn copy comes back without it.
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG37_005", Me, 1, 1, 4, ("KEYWORD_RESILIENT", "1"), ("REBORN", "1"))
            .Minion(31, "BG25_001", Me, 2, 2, 1, ("KEYWORD_RESILIENT", "1"), ("REBORN", "1"), ("TAUNT", "1"))
            .Minion(40, "BG36_207", Them, 1, 3, 6, ("KEYWORD_RESILIENT", "1"))
            .Minion(41, "BG36_207", Them, 2, 3, 6)
            .CombatStarts()
            .Block("ATTACK", Ref(30, "Hardy Felhound", "BG37_005", Me));

        var (_, tracker) = log.Replay(Cards);
        var ours = tracker.LastCapture!.Ours.Minions;
        var theirs = tracker.LastCapture.Theirs.Minions;

        Assert.Equal([true, true], ours.Select(m => m.Resilient));
        Assert.Equal([true, false], theirs.Select(m => m.Resilient));
        Assert.True(ours[0].RebornCopy().Resilient);
        Assert.False(ours[1].RebornCopy().Resilient);
        Assert.True(ours[1].RebornCopy().Taunt);
    }

    [Fact]
    public void The_divine_shield_value_is_captured_with_its_extra_hits()
    {
        // Power.log 2026-12-15 12:24 L601814: Timewarped Bubblebot's Start of Combat sets DIVINE_SHIELD 3 on a neighbour that
        // already had a shield, before the first regular attack (the capture).
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG37_005", Me, 1, 1, 4, ("DIVINE_SHIELD", "3"))
            .Minion(31, "BG25_001", Me, 2, 2, 1, ("DIVINE_SHIELD", "1"))
            .Minion(32, "BG36_207", Me, 3, 3, 6)
            .Minion(40, "BG36_207", Them, 1, 3, 6, ("DIVINE_SHIELD", "3"))
            .CombatStarts()
            .Block("ATTACK", Ref(30, "Hardy Felhound", "BG37_005", Me));

        var (_, tracker) = log.Replay(Cards);

        Assert.Equal([3, 1, 0], tracker.LastCapture!.Ours.Minions.Select(m => m.ShieldHits));
        Assert.Equal(3, Assert.Single(tracker.LastCapture.Theirs.Minions).ShieldHits);
    }

    [Fact]
    public void Timewarped_hardlight_prints_the_divine_shield_its_card_data_leaves_out()
    {
        // HearthstoneJSON 258741 gives the normal Hardlight no DIVINE_SHIELD mechanic (as above), though its text starts with
        // "Divine Shield.": the printed keyword comes from Traits.PrintedKeywordsMissingFromData, so a fresh copy has it. The
        // shield it has now is its tag (lost here).
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG37_176", Me, 1, 7, 7)
            .Minion(40, "BG36_207", Them, 1, 3, 6)
            .CombatStarts()
            .Block("ATTACK", Ref(30, "Timewarped Hardlight", "BG37_176", Me));

        var (_, tracker) = log.Replay(Cards);
        var hardlight = tracker.LastCapture!.Ours.Minions[0];

        Assert.False(hardlight.DivineShield);
        Assert.Equal(Keyword.DivineShield, hardlight.BaseKeywords & Keyword.DivineShield);
        Assert.True(hardlight.RebornCopy().DivineShield);
    }

    [Fact]
    public void Blood_gem_totals_on_minions_are_captured_on_both_sides()
    {
        // Tags 4235/4236 are what a minion gained from Blood Gems (its visible "Blood Gems" enchantment): real logs carry
        // them on combat copies of both players' minions (2026-11-05, 2026-11-15).
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG36_207", Me, 1, 30, 27, ("4235", "27"), ("4236", "24"))
            .Minion(40, "BG36_207", Them, 1, 3, 6, ("4235", "111"), ("4236", "96"))
            .CombatStarts()
            .Block("ATTACK", Ref(30, "Wolf Pup", "BG36_207", Me));

        var (_, tracker) = log.Replay(Cards);
        var ours = Assert.Single(tracker.LastCapture!.Ours.Minions);
        var theirs = Assert.Single(tracker.LastCapture.Theirs.Minions);

        Assert.Equal((27, 24), (ours.BloodGemAttack, ours.BloodGemHealth));
        Assert.Equal((111, 96), (theirs.BloodGemAttack, theirs.BloodGemHealth));
    }

    [Fact]
    public void Blood_gem_totals_come_from_the_blood_gems_enchantment_first()
    {
        // The visible "Blood Gems" enchantment (BG20_GEMe2) carries the totals in NUM_1/NUM_2 (12/12 on a real combat copy).
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG36_207", Me, 1, 15, 18)
            .Entity(31, "BG20_GEMe2", Me, "PLAY", "ENCHANTMENT", ("ATTACHED", "30"), ("TAG_SCRIPT_DATA_NUM_1", "12"), ("TAG_SCRIPT_DATA_NUM_2", "12"))
            .Minion(40, "BG36_207", Them, 1, 3, 6)
            .CombatStarts()
            .Block("ATTACK", Ref(30, "Wolf Pup", "BG36_207", Me));

        var (_, tracker) = log.Replay(Cards);
        var ours = Assert.Single(tracker.LastCapture!.Ours.Minions);

        Assert.Equal((12, 12), (ours.BloodGemAttack, ours.BloodGemHealth));
    }

    [Fact]
    public void Lock_and_load_fires_the_visible_shop_minion_once_when_the_board_has_room()
    {
        var capture = LoadedTavish(Me, "PLAY", spent: false);
        var shot = Assert.Single(capture.Ours.RemovedByExtras["BG22_HERO_000p_Alt"]);
        Assert.Equal(("BG32_236", 6, 7, true), (shot.CardId, shot.Attack, shot.Health, shot.DivineShield));
        Assert.Empty(capture.Theirs.RemovedByExtras);
        Assert.DoesNotContain(CombatSimulator.Explain(capture.Ours, false), e => e.CardId == "BG22_HERO_000p_Alt");

        var fight = SimTestKit.Fight(capture.Ours, capture.Theirs, oursFirst: false);
        Assert.Single(fight.Lines("summoned our BG32_236 6/7 DivineShield at 6"));
        Assert.Single(fight.Lines("our BG32_236 6/7 DivineShield attacks their BG32_236"));
        Assert.Equal(1, fight.Outcome);
    }

    [Theory]
    [InlineData(Them, "PLAY", false)]
    [InlineData(Me, "HAND", false)]
    [InlineData(Me, "SETASIDE", false)]
    [InlineData(Me, "PLAY", true)]
    public void Lock_and_load_never_reads_an_opposing_pick_a_hidden_minion_or_a_spent_shot(int controller, string zone, bool spent)
    {
        var capture = LoadedTavish(controller, zone, spent);
        Assert.Empty(capture.Ours.RemovedByExtras);
        Assert.Empty(capture.Theirs.RemovedByExtras);
        var fight = SimTestKit.Fight(capture.Ours, capture.Theirs, oursFirst: false);
        Assert.Empty(fight.Lines("summoned our "));
        Assert.Empty(fight.Lines("summoned their "));
    }

    private static BattlegroundsTracker.CombatCapture LoadedTavish(int controller, string zone, bool spent)
    {
        var power = $"[entityName=Lock and Load id=60 zone=PLAY zonePos=0 cardId=BG22_HERO_000p_Alt player={controller}]";
        var log = new PowerLog().BattlegroundsGame()
            .Entity(60, "BG22_HERO_000p_Alt", controller, "PLAY", "HERO_POWER")
            .Entity(70, "BG32_236", Them, zone, "MINION", ("ZONE_POSITION", "1"), ("ATK", "6"), ("HEALTH", "7"), ("DIVINE_SHIELD", "1"))
            .Block("PLAY", power)
            .Tag(power, "CARD_TARGET", "70")
            .Tag(Ref(70, "Aureate Laureate", "BG32_236", Them), "ZONE", "SETASIDE")
            .Tag(power, "BACON_HERO_POWER_ACTIVATED", "1")
            .End();
        for (var i = 0; i < 7; i++) log.Minion(30 + i, "BG32_236", Me, i + 1, 0, 1);
        log.Minion(40, "BG32_236", Them, 1, 2, 5).CombatStarts();
        if (spent) log.Block("TRIGGER", power).Tag(power, "BACON_HERO_POWER_ACTIVATED", "0").End();
        return log.Block("ATTACK", Ref(40, "Aureate Laureate", "BG32_236", Them)).Replay(Cards).Tracker.LastCapture!;
    }

    [Fact]
    public void Minions_a_player_card_removes_at_start_of_combat_are_remembered_by_its_card_id()
    {
        // A Rapid Reanimation-style destroy: the chosen minion leaves the board inside the hero power's TRIGGER block. It
        // reaches the side by the hero power's card id, not any minion's Remembered list; the opponent's side gets nothing.
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(30, "BG25_001", Me, 1, 7, 3, ("TAUNT", "1"))
            .Minion(31, "BG36_207", Me, 2, 3, 6)
            .Minion(40, "BG36_854", Them, 1, 2, 1)
            .Entity(60, "BG25_HERO_103p", Me, "PLAY", "HERO_POWER")
            .CombatStarts()
            .Block("TRIGGER", "[entityName=Rapid Reanimation id=60 zone=PLAY zonePos=0 cardId=BG25_HERO_103p player=5]")
            .Tag(Ref(30, "Risen Rider", "BG25_001", Me), "ZONE", "GRAVEYARD")
            .End()
            .Block("ATTACK", Ref(31, "Wolf Pup", "BG36_207", Me));

        var (_, tracker) = log.Replay(Cards);
        var capture = tracker.LastCapture!;

        var removed = Assert.Single(capture.Ours.RemovedByExtras["BG25_HERO_103p"]);
        Assert.Equal(("BG25_001", 7, 3, true), (removed.CardId, removed.Attack, removed.Health, removed.Taunt));
        Assert.Empty(Assert.Single(capture.Ours.Minions).Remembered);
        Assert.Empty(capture.Theirs.RemovedByExtras);
    }

    [Fact]
    public void A_removed_minion_remembers_the_slot_it_stood_in()
    {
        // Power.log 2026-12-14 22:05: the game sets ZONE_POSITION to 0 before ZONE (L469685..L469686), so the slot is the
        // value before that 0. Rapid Reanimation's copy goes one slot right of it.
        var log = new PowerLog()
            .BattlegroundsGame()
            .Minion(29, "BG36_207", Me, 1, 3, 6)
            .Minion(30, "BG25_001", Me, 2, 7, 3)
            .Minion(40, "BG36_854", Them, 1, 2, 1)
            .Entity(60, "BG25_HERO_103p", Me, "PLAY", "HERO_POWER")
            .CombatStarts()
            .Block("TRIGGER", "[entityName=Rapid Reanimation id=60 zone=PLAY zonePos=0 cardId=BG25_HERO_103p player=5]")
            .Tag(Ref(30, "Risen Rider", "BG25_001", Me), "ZONE_POSITION", "0")
            .Tag(Ref(30, "Risen Rider", "BG25_001", Me), "ZONE", "GRAVEYARD")
            .End()
            .Block("ATTACK", Ref(29, "Wolf Pup", "BG36_207", Me));

        var (_, tracker) = log.Replay(Cards);

        Assert.Equal(2, Assert.Single(tracker.LastCapture!.Ours.RemovedByExtras["BG25_HERO_103p"]).RemovedFromSlot);
    }

    private static string Ref(int id, string name, string cardId, int player) =>
        $"[entityName={name} id={id} zone=PLAY zonePos=1 cardId={cardId} player={player}]";

    [CardEffect("BG36_207")]
    private sealed class WolfPupStub : CombatEffect
    {
        public override void OnAttack(Fight fight, Unit self, Unit target)
        {
        }
    }

    [CardEffect("BG_TEST_DR_e")]
    private sealed class GrantedDeathrattleStub : CombatEffect
    {
        public override void Deathrattle(Fight fight, Unit self)
        {
        }
    }

    /// <summary>Builds GameState lines of a Battlegrounds Power.log.</summary>
    private sealed class PowerLog
    {
        private readonly List<string> _lines = new();

        public GameState? State { get; private set; }

        public PowerLog Power(string body)
        {
            _lines.Add("D 21:15:00.0000000 GameState.DebugPrintPower() - " + body);
            return this;
        }

        public PowerLog BattlegroundsGame() => Power("CREATE_GAME")
            .Power("    GameEntity EntityID=1")
            .Power("        tag=CARDTYPE value=GAME")
            .Power($"    Player EntityID=2 PlayerID={Me} GameAccountId=[hi=144115198130930503 lo=11]")
            .Power($"        tag=CONTROLLER value={Me}")
            .Power("        tag=CARDTYPE value=PLAYER")
            .Power("        tag=BACON_BLOODGEMBUFFATKVALUE value=3")
            .Power($"    Player EntityID=3 PlayerID={Them} GameAccountId=[hi=0 lo=0]")
            .Power($"        tag=CONTROLLER value={Them}")
            .Power("        tag=CARDTYPE value=PLAYER")
            .Power("        tag=BACON_DUMMY_PLAYER value=1")
            .GameLine("GameType=GT_BATTLEGROUNDS")
            .GameLine($"PlayerID={Me}, PlayerName=Me#1234")
            .GameLine($"PlayerID={Them}, PlayerName=Bob's Opponent");

        public PowerLog GameLine(string body)
        {
            _lines.Add("D 21:15:00.0000000 GameState.DebugPrintGame() - " + body);
            return this;
        }

        public PowerLog Entity(int id, string cardId, int controller, string zone, string cardType, params (string Tag, string Value)[] tags)
        {
            Power($"FULL_ENTITY - Creating ID={id} CardID={cardId}");
            Power($"    tag=CONTROLLER value={controller}");
            Power($"    tag=CARDTYPE value={cardType}");
            Power($"    tag=ZONE value={zone}");
            foreach (var (tag, value) in tags)
            {
                Power($"    tag={tag} value={value}");
            }

            return this;
        }

        public PowerLog Minion(int id, string cardId, int controller, int position, int attack, int health, params (string Tag, string Value)[] tags) =>
            Entity(id, cardId, controller, "PLAY", "MINION",
                   [("ZONE_POSITION", position.ToString()), ("ATK", attack.ToString()), ("HEALTH", health.ToString()), .. tags]);

        public PowerLog CombatStarts() => Power("TAG_CHANGE Entity=GameEntity tag=BOARD_VISUAL_STATE value=2 ");

        public PowerLog Block(string type, string entity) =>
            Power($"BLOCK_START BlockType={type} Entity={entity} EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ");

        public PowerLog Tag(string entity, string tag, string value) => Power($"TAG_CHANGE Entity={entity} tag={tag} value={value} ");

        public PowerLog End() => Power("BLOCK_END");

        public (GameState Game, BattlegroundsTracker Tracker) Replay(CardDb cards, EffectRegistry? effects = null)
        {
            var parser = new PowerParser(new DateOnly(2026, 10, 21));
            var tracker = new BattlegroundsTracker { Cards = cards, Effects = effects ?? EffectRegistry.Default };
            parser.AddListener(tracker);
            foreach (var line in _lines)
            {
                parser.Feed(line);
            }

            parser.Flush();
            State = parser.Game!;
            Assert.Equal(Me, State.LocalPlayerId);
            return (State, tracker);
        }
    }
}
