using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Replay;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

public sealed partial class DuosReplayTests
{
    // In anonymised Duos logs either combatant can be announced first. With the partner first the player
    // id changes well before HERO_ENTITY. In the next leg the hero changes before the player id.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_local_panel_survives_a_partner_leg_in_both_signal_orders(bool partnerFirst)
    {
        const string hero = "TB_BaconShop_HERO_50";
        const string spell = "TB_BaconShop_HP_050";
        const string partnerHero = "TB_BaconShop_HERO_08";
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(125, "BG30_MagicItem_888", Me, "PLAY", "BATTLEGROUND_TRINKET"),
            .. Entity(130, "BG26_801", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", partnerFirst ? Partner : Me),
            Tag(11, "ZONE", "SETASIDE"), Tag(125, "ZONE", "SETASIDE"),
            Tag(130, "ZONE", "SETASIDE"), Tag(10, "ZONE", "SETASIDE"),
            .. Entity(121, partnerHero, Me, "PLAY", "HERO", "HEALTH=30"),
            Tag(121, "PLAYER_ID", Partner), Player("HERO_ENTITY", 121),
            .. Entity(122, "TB_BaconShop_HP_008", Me, "PLAY", "HERO_POWER"),
            .. Entity(124, "BG32_MagicItem_817", Me, "PLAY", "BATTLEGROUND_TRINKET"),
            .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Start("ATTACK", 120), Tag(120, "DAMAGE", 1), End,
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            Tag(121, "ZONE", "REMOVEDFROMGAME"), Tag(122, "ZONE", "REMOVEDFROMGAME"),
            Tag(124, "ZONE", "REMOVEDFROMGAME"), Tag(120, "ZONE", "REMOVEDFROMGAME"),
            Tag(10, "ZONE", "PLAY"), Player("HERO_ENTITY", 10),
            Tag(11, "ZONE", "PLAY"), Tag(125, "ZONE", "PLAY"), Tag(130, "ZONE", "PLAY"),
            .. Entity(131, "BGS_100", Me, "PLAY", "MINION", "ZONE_POSITION=2"),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            Start("ATTACK", 131), Tag(10, "ARMOR", 17), End,
            Game("TURN", 3), Player("BACON_CURRENT_COMBAT_PLAYER_ID", 0),
        ]);
        var lines = recorder.Events;
        Assert.Contains(lines, e => e.Contains(" P PLAY 1 BG25_011 MINION", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, e => e.Contains(" P PLAY 1 BG26_801 ", StringComparison.Ordinal));
        Assert.Contains(lines, e => e.Contains(" L PLAY 2 BGS_100 MINION", StringComparison.Ordinal));
        foreach (var card in new[] { hero, spell, "BG30_MagicItem_888" })
        {
            var id = IdOf(lines, card);
            Assert.DoesNotContain($"X {id}", lines);
            Assert.Single(lines, e => e.Contains($" {card} ", StringComparison.Ordinal) && e.StartsWith("E ", StringComparison.Ordinal));
        }

        Assert.Contains($"V {IdOf(lines, hero)} ARMOR 17", lines);
        Assert.Equal([spell], recorder.Battlegrounds.HeroPowers);
        Assert.Equal(["BG30_MagicItem_888"], recorder.Battlegrounds.Trinkets);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        foreach (var card in new[] { partnerHero, "TB_BaconShop_HP_008", "BG32_MagicItem_817" })
        {
            Assert.DoesNotContain(lines, e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains($" {card} ", StringComparison.Ordinal));
            Assert.DoesNotContain($" {card} ", shared, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(Partner, true)]
    [InlineData(Partner, false)]
    [InlineData(Me, true)]
    public void A_confirmed_team_hero_can_finish_the_enemy_without_a_second_portrait(int fighter, bool heroBeforeAttack)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Tag(110, "ARMOR", 4),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", fighter), Tag(10, "ZONE", "SETASIDE"),
            .. Entity(121, fighter == Partner ? "TB_BaconShop_HERO_08" : "TB_BaconShop_HERO_50", Me, "PLAY", "HERO", "HEALTH=30", $"PLAYER_ID={fighter}"),
            .. heroBeforeAttack ? new[] { Player("HERO_ENTITY", 121) } : Array.Empty<string>(),
            Start("TRIGGER", 46), Start("ATTACK", 121),
            Tag(110, "ARMOR", 0), Tag(110, "DAMAGE", 5), End, End,
            .. heroBeforeAttack ? Array.Empty<string>() : new[] { Player("HERO_ENTITY", 121) },
            Tag(121, "ZONE", "REMOVEDFROMGAME"), Tag(110, "ZONE", "REMOVEDFROMGAME"),
            Tag(10, "ZONE", "PLAY"), Player("HERO_ENTITY", 10), Game("BOARD_VISUAL_STATE", 1),
            Game("TURN", 3),
        ]);
        var outcome = Assert.Single(recorder.Events, e => e.StartsWith("f ", StringComparison.Ordinal));
        Assert.Equal("f WIN 0 9", outcome);
        Assert.Single(recorder.Events, e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains(" L PLAY 0 TB_BaconShop_HERO_50 HERO", StringComparison.Ordinal));
        Assert.DoesNotContain(recorder.Events, e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains(" TB_BaconShop_HERO_08 ", StringComparison.Ordinal));
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.Contains("f WIN 0 9", shared, StringComparison.Ordinal);
    }

    [Fact]
    public void A_restored_tavern_card_can_precede_the_returning_hero_and_fighter()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            Tag(101, "ZONE", "SETASIDE"), Tag(10, "ZONE", "SETASIDE"),
            .. Entity(121, "TB_BaconShop_HERO_08", Me, "PLAY", "HERO", "HEALTH=30", "PLAYER_ID=5"),
            Player("HERO_ENTITY", 121), Tag(101, "ZONE", "PLAY"),
            Tag(10, "ZONE", "PLAY"), Player("HERO_ENTITY", 10), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            Start("ATTACK", 101), Tag(111, "DAMAGE", 4), End,
            Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3),
        ]);
        Assert.DoesNotContain(recorder.Events, e => e.Contains(" P PLAY 1 BG26_801 ", StringComparison.Ordinal));
        Assert.Equal(2, recorder.Events.Count(e => e.Contains(" L PLAY 1 BG26_801 ", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("HERO_POWER", "TB_BaconShop_HP_008")]
    [InlineData("BATTLEGROUND_TRINKET", "BG32_MagicItem_817")]
    public void A_late_tag_on_a_partner_card_cannot_move_it_to_the_local_panel(string type, string card)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. Entity(121, "TB_BaconShop_HERO_08", Me, "PLAY", "HERO", "HEALTH=30", "PLAYER_ID=5"),
            Player("HERO_ENTITY", 121), .. Entity(122, card, Me, "PLAY", type),
            Player("HERO_ENTITY", 10), Tag(122, "ZONE_POSITION", 1),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me), Tag(122, "ZONE_POSITION", 2),
            Game("BOARD_VISUAL_STATE", 1), Tag(122, "ZONE_POSITION", 3),
            Tag(122, "ZONE", "REMOVEDFROMGAME"), Game("TURN", 3),
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.DoesNotContain($" {card} ", shared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public void The_old_combat_portrait_is_never_our_hero_after_the_visual_end(bool? clearBefore)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. Entity(121, "TB_BaconShop_HERO_08", Me, "PLAY", "HERO", "HEALTH=30", "PLAYER_ID=5"),
            Player("HERO_ENTITY", 121), Player("HERO_ENTITY", 10),
            .. clearBefore == true ? new[] { Tag(121, "PLAYER_ID", 0) } : Array.Empty<string>(),
            Game("BOARD_VISUAL_STATE", 1), Tag(121, "ZONE_POSITION", 2),
            .. clearBefore == false ? new[] { Tag(121, "PLAYER_ID", 0) } : Array.Empty<string>(),
            Game("TURN", 3), Tag(121, "ZONE", "REMOVEDFROMGAME"),
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.DoesNotContain(" L PLAY 2 TB_BaconShop_HERO_08 ", shared, StringComparison.Ordinal);
        Assert.DoesNotContain(recorder.Events, e => e.Contains(" TB_BaconShop_HERO_08 HERO", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_temporary_hero_announced_before_the_fighter_cannot_take_the_local_slot(bool returnLate)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            Game("TURN", 2),
            .. Entity(121, "TB_BaconShop_HERO_08", Me, "SETASIDE", "HERO", "HEALTH=30"),
            Player("HERO_ENTITY", 121), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            Tag(121, "PLAYER_ID", Partner), Tag(10, "PLAYER_ID", 0), Tag(121, "PLAYER_ID", 0),
            .. returnLate ? Array.Empty<string>() : new[] { Player("HERO_ENTITY", 10) },
            Game("TURN", 3), Tag(10, "PLAYER_ID", Me),
            .. returnLate ? new[] { Player("HERO_ENTITY", 10) } : Array.Empty<string>(),
            Game("TURN", 4), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            Tag(10, "DAMAGE", 5), Game("TURN", 5),
        ]);
        Assert.Equal(["f TIE 0 0", "f LOSS 5 0"], recorder.Events.Where(e => e.StartsWith("f ", StringComparison.Ordinal)));
        Assert.DoesNotContain(recorder.Events, e => e.Contains(" TB_BaconShop_HERO_08 ", StringComparison.Ordinal));
        Assert.DoesNotContain($"X {IdOf(recorder.Events, "TB_BaconShop_HERO_50")}", recorder.Events);
    }

    [Theory]
    [InlineData("HAND", "MINION", "BG25_011")]
    [InlineData("PLAY", "HERO_POWER", "TB_BaconShop_HP_008")]
    [InlineData("PLAY", "BATTLEGROUND_TRINKET", "BG32_MagicItem_817")]
    public void The_shared_controller_is_not_proof_of_ownership_before_the_fighter_is_known(string zone, string type, string card)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            Game("TURN", 2), Game("BOARD_VISUAL_STATE", 2),
            .. Entity(122, card, Me, zone, type), Tag(122, "ZONE_POSITION", 2),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            Tag(122, "ZONE_POSITION", 1), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            Tag(122, "ZONE_POSITION", 0), Game("TURN", 3), Tag(122, "ZONE_POSITION", 1),
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.DoesNotContain($" {card} ", shared, StringComparison.Ordinal);
    }

    [Fact]
    public void Our_combat_reward_returns_with_our_hand_even_if_the_fighter_tag_is_late()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            .. Entity(122, "BG34_637t", Me, "HAND", "MINION", "ZONE_POSITION=1"),
            Tag(122, "ZONE", "SETASIDE"), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. Entity(123, "BG34_634t", Me, "HAND", "MINION", "ZONE_POSITION=1"),
            Tag(122, "ZONE", "HAND"), Game("TURN", 3), Tag(122, "ZONE_POSITION", 2),
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.Equal(2, shared.Split('\n').Count(line => line.Contains(" L HAND 1 BG34_637t MINION", StringComparison.Ordinal)));
        Assert.DoesNotContain(" BG34_634t ", shared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Confirmed_local_fighter_keeps_a_card_gained_during_combat(bool teammateKnown)
    {
        var recorder = Run([.. HdtSetup(),
            .. teammateKnown ? new[] { Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner) } : Array.Empty<string>(),
            .. Entity(130, "BG34_682", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            Start("TRIGGER", 130), .. Entity(122, "BG34_689", Me, "HAND", "SPELL", "ZONE_POSITION=1"), End,
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner), Tag(122, "ZONE_POSITION", 2),
            .. Entity(123, "BG20_GEM", Me, "HAND", "SPELL", "ZONE_POSITION=1"), Game("TURN", 3),
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.Contains(" L HAND 1 BG34_689 SPELL", shared, StringComparison.Ordinal);
        Assert.DoesNotContain(" BG20_GEM ", shared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_unknown_hand_card_stays_private_when_the_local_fighter_appears_later_or_never(bool switchedBack)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(121, "TB_BaconShop_HERO_08", Bob, "PLAY", "HERO", "PLAYER_ID=5", "BACON_DUO_TEAM_ID=1"),
            Game("TURN", 2),
            .. switchedBack ? new[] { Player("HERO_ENTITY", 121) } : Array.Empty<string>(),
            .. Entity(122, "BG25_011", Me, "HAND", "MINION"),
            .. switchedBack ? new[] { Player("HERO_ENTITY", 10), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me) } : Array.Empty<string>(),
            Game("TURN", 3), Tag(122, "ZONE_POSITION", 1),
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.DoesNotContain(" BG25_011 ", shared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("BG30_Trinket_1st", "BG30_MagicItem_888")]
    [InlineData("BG30_Trinket_2nd", "BG32_MagicItem_364")]
    public void An_empty_local_trinket_slot_survives_parking_before_we_choose_a_trinket(string slot, string choice)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(122, slot, Me, "PLAY", "BATTLEGROUND_TRINKET"),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            Tag(122, "ZONE", "SETASIDE"), Tag(122, "ZONE", "PLAY"),
            Game("TURN", 3), $"DebugPrintPower() - CHANGE_ENTITY - Updating Entity=122 CardID={choice}",
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.Contains($" {choice} BATTLEGROUND_TRINKET", shared, StringComparison.Ordinal);
        Assert.DoesNotContain(slot, shared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Empty_slots_seen_only_on_a_partner_or_transferred_to_them_are_not_ours(bool transferred)
    {
        var slot = Entity(122, "BG30_Trinket_1st", Me, "PLAY", "BATTLEGROUND_TRINKET");
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. transferred ? slot : Array.Empty<string>(),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. transferred ? new[] { Tag(122, "CONTROLLER", Partner), Tag(122, "CONTROLLER", Me) } : slot,
            Game("TURN", 3), "DebugPrintPower() - CHANGE_ENTITY - Updating Entity=122 CardID=BG30_MagicItem_888",
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.DoesNotContain(" BG30_MagicItem_888 ", shared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_parked_hand_card_cannot_share_its_replacement_or_be_reassigned_by_id(bool transferred, bool transformed)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            .. Entity(122, "BG34_637t", Me, "HAND", "MINION", "ZONE_POSITION=1"),
            Tag(122, "ZONE", "SETASIDE"), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. transferred ? new[] { Tag(122, "CONTROLLER", Partner) } : Array.Empty<string>(),
            .. transformed ? new[] { "DebugPrintPower() - CHANGE_ENTITY - Updating Entity=122 CardID=BG34_634t" } : Array.Empty<string>(),
            .. transferred ? new[] { Tag(122, "CONTROLLER", Me) } : Array.Empty<string>(),
            Tag(122, "ZONE", "HAND"), Game("TURN", 3), Tag(122, "ZONE_POSITION", 2),
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.DoesNotContain(" BG34_634t ", shared, StringComparison.Ordinal);
        Assert.Single(shared.Split('\n'), line => line.Contains(" BG34_637t ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_parked_local_portrait_or_a_conflicting_fighter_does_not_confirm_a_new_hand_card(bool parked)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            parked ? Tag(10, "ZONE", "SETASIDE") : Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. Entity(122, "BG25_011", Me, "HAND", "MINION"), Game("TURN", 3),
        ]);
        Assert.DoesNotContain(recorder.Events, e => e.Contains(" BG25_011 ", StringComparison.Ordinal));
    }

    [Fact]
    public void The_shared_controller_keeps_a_card_already_seen_in_our_hand()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(122, "BG25_011", Me, "HAND", "MINION", "ZONE_POSITION=1"),
            Game("TURN", 2), Game("BOARD_VISUAL_STATE", 2), Tag(122, "ZONE_POSITION", 2),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner), Game("TURN", 3),
        ]);
        var events = recorder.Events;
        var id = IdOf(events, "BG25_011");
        Assert.Contains(events, e => e.StartsWith($"E {id} L HAND ", StringComparison.Ordinal));
        Assert.DoesNotContain($"X {id}", events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_our_own_tavern_play_confirms_a_hidden_hand_card_from_a_partner_leg(bool ours)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. Entity(122, "BG25_011", Me, "HAND", "MINION"),
            Game("TURN", 3), Tag(122, "ZONE_POSITION", 1),
            Start(ours ? "PLAY" : "TRIGGER", 122), Tag(122, "ZONE", "PLAY"), End,
            Game("TURN", 4), Game("BOARD_VISUAL_STATE", 2),
        ]);
        var events = recorder.Events;
        var play = Array.FindIndex(events.ToArray(), e => e.StartsWith("M PLAY ", StringComparison.Ordinal));
        if (ours)
        {
            Assert.True(play > 0);
            Assert.Contains(events.Skip(play + 1), e => e.Contains(" L PLAY 1 BG25_011 ", StringComparison.Ordinal));
        }
        else
        {
            Assert.DoesNotContain(events, e => e.Contains(" BG25_011 ", StringComparison.Ordinal));
        }

        Assert.DoesNotContain(events, e => e.Contains(" L HAND ", StringComparison.Ordinal) && e.Contains(" BG25_011 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Restoring_the_fighter_after_a_visual_end_does_not_open_another_fight_this_turn()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            Game("BOARD_VISUAL_STATE", 1), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me), Game("TURN", 3),
            Game("TURN", 4), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner), Game("TURN", 5),
        ]);
        Assert.Single(recorder.Events, e => e.StartsWith("F 1 ", StringComparison.Ordinal));
        Assert.Single(recorder.Events, e => e.StartsWith("F 2 ", StringComparison.Ordinal));
        Assert.Equal(2, recorder.Events.Count(e => e.StartsWith("f ", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_local_and_partner_health_changes_are_one_team_hit()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner), Tag(10, "ZONE", "SETASIDE"),
            .. Entity(121, "TB_BaconShop_HERO_08", Me, "PLAY", "HERO", "HEALTH=30", "PLAYER_ID=5"),
            Player("HERO_ENTITY", 121), Start("TRIGGER", 46), Start("ATTACK", 110),
            Tag(121, "DAMAGE", 6), Tag(10, "DAMAGE", 6), End, End,
            Tag(121, "ZONE", "REMOVEDFROMGAME"), Tag(10, "ZONE", "PLAY"),
            Player("HERO_ENTITY", 10), Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3),
        ]);
        Assert.Equal("f LOSS 6 0", Assert.Single(recorder.Events, e => e.StartsWith("f ", StringComparison.Ordinal)));
    }

    [Fact]
    public void An_unconfirmed_hero_on_our_controller_cannot_win_for_the_team()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. Entity(121, "TB_BaconShop_HERO_08", Me, "PLAY", "HERO", "HEALTH=30", "PLAYER_ID=7"),
            Player("HERO_ENTITY", 121), Start("ATTACK", 121), Tag(110, "DAMAGE", 5), End,
            Player("HERO_ENTITY", 10), Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3),
        ]);
        Assert.Contains("f TIE 0 0", recorder.Events);
    }

    [Fact]
    public void A_power_set_aside_in_combat_and_never_returned_leaves_the_panel_before_the_next_shop()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            Tag(11, "ZONE", "SETASIDE"), Game("TURN", 3),
            .. Entity(125, "BG20_HERO_202p", Me, "PLAY", "HERO_POWER"),
        ]);
        var id = IdOf(recorder.Events, "TB_BaconShop_HP_050");
        Assert.Contains($"X {id}", recorder.Events);
        Assert.Equal(["BG20_HERO_202p"], recorder.Battlegrounds.HeroPowers);
    }

    [Fact]
    public void Clearing_an_old_player_id_cannot_turn_a_confirmed_partner_into_us()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            Tag(10, "PLAYER_ID", 0),
            .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Game("TURN", 3),
        ]);
        Assert.Contains(recorder.Events, e => e.Contains(" P PLAY 1 BG25_011 ", StringComparison.Ordinal));
    }

    [Fact]
    public void The_initial_fighter_still_applies_before_an_unconfirmed_hero_swap()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Player("HERO_ENTITY", 0),
            .. Entity(121, "BG26_801", Me, "PLAY", "MINION", "ZONE_POSITION=2"),
            Game("TURN", 3),
        ]);
        Assert.Contains(recorder.Events, e => e.Contains(" P PLAY 1 BG25_011 ", StringComparison.Ordinal));
        Assert.Contains(recorder.Events, e => e.Contains(" P PLAY 2 BG26_801 ", StringComparison.Ordinal));
    }
}
