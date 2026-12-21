using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Tracking;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

public sealed partial class DuosReplayTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void The_simulator_sees_our_hand_but_never_a_teammates_card_moved_to_our_controller(bool announce, bool parked)
    {
        var (_, recorder, tracker) = Play([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(170, "BG32_236", Me, "HAND", "MINION", "ZONE_POSITION=1"),
            .. CombatSetup(), Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4),
            .. announce ? new[] { Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me) } : Array.Empty<string>(),
            .. Entity(171, "BG25_001", Partner, parked ? "SETASIDE" : "HAND", "MINION", "ZONE_POSITION=2"),
            Tag(171, "CONTROLLER", Me), Tag(171, "ZONE", "HAND"),
            Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), End,
            Start("TRIGGER", 171), Tag(171, "ATK", 99), End, Game("TURN", 3)]);
        var capture = Assert.Single(tracker.Captures);
        Assert.Equal("BG32_236", Assert.Single(capture.Capture.Ours.Hand).CardId);
        Assert.NotNull(capture.Transcript);
        Assert.DoesNotContain(capture.Transcript.Events, e => e.Entity == 171 || e.Value == 99);
        Assert.DoesNotContain(recorder.Events, e => e.Contains(" BG25_001 ", StringComparison.Ordinal));
    }

    [Fact]
    public void The_board_can_summon_a_card_without_disclosing_the_other_hand_in_the_transcript()
    {
        var (_, _, tracker) = Play([.. PartnerOpens(true),
            .. Entity(171, "BG25_001", Me, "HAND", "MINION", "ZONE_POSITION=2"),
            Start("TRIGGER", 171), Tag(171, "ATK", 99), End,
            Tag(171, "ATK", 3), Tag(171, "ZONE", "PLAY"), Game("TURN", 3)]);
        var transcript = Assert.Single(tracker.Captures).Transcript;
        Assert.NotNull(transcript);
        var entry = Assert.Single(transcript.Events, e => e.Entity == 171);
        Assert.Equal(BattlegroundsTracker.CombatEventKind.Summon, entry.Kind);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_public_attack_alone_never_confirms_ownership_of_a_private_hand(bool opening)
    {
        var signals = PartnerOpens(visual: true).ToList();
        Assert.True(signals.Remove(Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner)));
        Assert.True(signals.Remove(Player("HERO_ENTITY", 121)));
        if (!opening)
        {
            signals = [.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
                .. CombatSetup(), Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), End,
                Start("DEATHS", 1), Tag(101, "ZONE", "GRAVEYARD"), End, Tag(10, "ZONE", "SETASIDE"),
                .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
                Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner), Start("ATTACK", 120), End];
        }
        else
        {
            signals.Add(Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner));
            signals.Add(Player("HERO_ENTITY", 121));
        }

        var recorder = Run([.. signals, Tag(120, "ZONE", "HAND"), Tag(120, "ATK", 99),
            Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3), Tag(120, "ZONE_POSITION", 2)]);
        var events = recorder.Events;
        var id = IdOf(events, "BG25_011");
        Assert.Contains(events, e => e.StartsWith($"M ATTACK {id} ", StringComparison.Ordinal));
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.DoesNotContain(shared.Split('\n'), line => line.Contains(" HAND ", StringComparison.Ordinal)
            && line.Contains(" BG25_011 ", StringComparison.Ordinal));
        Assert.DoesNotContain($"V {id} ATK 99", shared, StringComparison.Ordinal);
        Assert.Contains(events, e => e.Contains(" P PLAY 1 BG25_011 ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_summoned_card_from_the_partner_hand_is_visible_only_on_their_combat_board(bool separate)
    {
        var recorder = Run([.. separate ? DuosSetup() : HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), .. Entity(123, "BG32_330", Partner, "HAND", "MINION", "ZONE_POSITION=1"),
            Tag(123, "CONTROLLER", Me), Tag(123, "ZONE", "PLAY"),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner), Start("ATTACK", 123), End,
            Start("DEATHS", 1), Tag(123, "ZONE", "GRAVEYARD"), End, Game("TURN", 3)]);
        var events = recorder.Events;
        Assert.Contains(events, e => e.Contains(" P PLAY 1 BG32_330 ", StringComparison.Ordinal));
        var id = IdOf(events, "BG32_330");
        Assert.Contains(events, e => e.StartsWith($"M ATTACK {id} ", StringComparison.Ordinal));
        Assert.Contains($"Y {id}", events);
        Assert.DoesNotContain(events, e => e.Contains(" HAND ", StringComparison.Ordinal) && e.Contains(" BG32_330 ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Updating_a_previous_hero_team_is_not_a_fighter_change(int team)
    {
        var (_, recorder, tracker) = Play([.. PartnerOpens(visual: true), Tag(121, "BACON_DUO_TEAM_ID", 1),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me), Tag(121, "BACON_DUO_TEAM_ID", team),
            Tag(10, "ZONE", "PLAY"), Start("ATTACK", 10), Tag(110, "DAMAGE", 5), End, Game("TURN", 3)]);
        Assert.Contains("f WIN 0 5", recorder.Events);
        Assert.Equal(5, Assert.Single(tracker.Combats).DamageDealt);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(121)]
    public void A_stale_team_tag_cannot_restore_a_parked_copy_or_capture_the_partner_hand(int hero)
    {
        var (_, recorder, tracker) = Play([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4), Tag(10, "ZONE", "SETASIDE"),
            .. Entity(121, "TB_BaconShop_HERO_50", Me, "PLAY", "HERO", "PLAYER_ID=1", "HEALTH=30"),
            Player("HERO_ENTITY", 121), Tag(121, "ZONE", "SETASIDE"),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner), Tag(hero, "BACON_DUO_TEAM_ID", 1),
            .. Entity(171, "BG25_001", Partner, "HAND", "MINION"), Tag(171, "CONTROLLER", Me),
            Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), End, Game("TURN", 3)]);
        var first = Assert.Single(tracker.Captures).Capture.Ours;
        Assert.Empty(first.Hand);
        Assert.Equal(Partner, first.PlayerId);
        Assert.DoesNotContain(recorder.Events, e => e.Contains(" BG25_001 ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_minion_on_a_portrait_with_a_late_team_tag_attacks_on_the_partner_board()
    {
        var recorder = Run([.. HdtSetup(), .. CombatSetup(),
            .. Entity(121, "TB_BaconShop_HERO_08", Me, "PLAY", "HERO", "PLAYER_ID=5"),
            Player("HERO_ENTITY", 121),
            .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Tag(121, "BACON_DUO_TEAM_ID", 1), Start("ATTACK", 120), End, Game("TURN", 3)]);
        var events = recorder.Events;
        Assert.Contains(events, e => e.Contains(" P PLAY 1 BG25_011 ", StringComparison.Ordinal));
        var id = IdOf(events, "BG25_011");
        Assert.Contains(events, e => e.StartsWith($"M ATTACK {id} ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Shared_damage_can_arrive_after_the_attack_on_the_combat_copy(bool proposed)
    {
        var (_, recorder, tracker) = Play([.. HdtSetup(), .. CombatSetup(), Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4),
            Tag(10, "ZONE", "SETASIDE"),
            .. Entity(121, "TB_BaconShop_HERO_50", Me, "PLAY", "HERO", "PLAYER_ID=1", "HEALTH=30"),
            Player("HERO_ENTITY", 121), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            Start("ATTACK", 110), proposed ? Game("PROPOSED_DEFENDER", 121) : Tag(121, "DEFENDING", 1),
            Tag(121, "DAMAGE", 5), End, Tag(10, "DAMAGE", 5),
            Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3), Tag(10, "DAMAGE", 8)]);
        Assert.Contains("f LOSS 5 0", recorder.Events);
        var match = Assert.Single(tracker.Combats);
        Assert.Equal(("Loss", 5), (match.Result, match.DamageTaken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_tavern_hand_spell_that_turns_into_a_golden_minion_keeps_its_replay_id(bool lateTurn)
    {
        var (game, recorder, tracker) = Play([.. HdtSetup(), .. Entity(171, "BG36_520t", Me, "HAND", "SPELL", "ZONE_POSITION=1"),
            Game("TURN", 2), Game("BOARD_VISUAL_STATE", 2), Tag(171, "ZONE", "SETASIDE"), Tag(171, "ZONE", "HAND"),
            Game("BOARD_VISUAL_STATE", 1), .. lateTurn ? Array.Empty<string>() : new[] { Game("TURN", 3) }, Start("TRIGGER", 171),
            "DebugPrintPower() - CHANGE_ENTITY - Updating Entity=171 CardID=BG26_146_G",
            "DebugPrintPower() - tag=CARDTYPE value=MINION", "DebugPrintPower() - tag=ATK value=4",
            "DebugPrintPower() - tag=HEALTH value=4", "DebugPrintPower() - tag=PREMIUM value=1", End,
            .. lateTurn ? new[] { Game("TURN", 3) } : Array.Empty<string>(), Tag(171, "ZONE_POSITION", 2), Game("TURN", 4)]);
        var events = recorder.Events;
        // The hand leaves the replay during a partner's leg. Compare the returned card.
        var id = events.Last(e => e.Contains(" L HAND 1 BG36_520t SPELL", StringComparison.Ordinal)).Split(' ')[1];
        Assert.Equal(id, IdOf(events, "BG26_146_G"));
        Assert.Contains("BG26_146_G", tracker.BuildView(game).Hand);
        Assert.Contains(events, line => line.StartsWith($"E {id} L HAND 1 BG26_146_G MINION", StringComparison.Ordinal));
    }

    [Fact]
    public void Buying_a_frozen_tavern_spell_after_battle_still_puts_it_in_our_hand()
    {
        var recorder = Run([.. HdtSetup(), Start("PLAY", 43), Tag(52, "FROZEN", 1), End,
            Game("TURN", 2), Game("BOARD_VISUAL_STATE", 2), Tag(52, "ZONE_POSITION", 2),
            Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3), Tag(52, "FROZEN", 0),
            Start("PLAY", 40), Tag(40, "CARD_TARGET", 52), Tag(52, "CONTROLLER", Me), Tag(52, "ZONE", "HAND"),
            Tag(52, "ZONE_POSITION", 1), End, Game("TURN", 4), Game("BOARD_VISUAL_STATE", 2)]);
        var text = recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData());
        var buy = Assert.Single(BattlegroundsMatchReplay.Parse(text)!.Frames, f => f.Kind == MatchStepKind.Buy);
        Assert.Equal("BG28_810", buy.Actor?.CardId);
        Assert.Contains(buy.Cards, c => c is { CardId: "BG28_810", Type: "BATTLEGROUND_SPELL", Side: 'L', Zone: "HAND", Position: 1 });
    }
}
