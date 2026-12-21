using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Tracking;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

public sealed partial class DuosReplayTests
{
    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void The_fighter_can_be_named_before_the_entity_for_their_portrait(bool sameTeam, bool teamAtCreation)
    {
        var team = sameTeam ? 1 : 2;
        var (_, recorder, tracker) = Play([.. HdtSetup(), .. CombatSetup(), Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me), Player("HERO_ENTITY", 121),
            .. Entity(121, "TB_BaconShop_HERO_08", Me, "PLAY", "HERO", "HEALTH=30", "PLAYER_ID=5",
                $"BACON_DUO_TEAM_ID={(teamAtCreation ? team : 0)}"),
            Tag(121, "BACON_DUO_TEAM_ID", team),
            .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Start("ATTACK", 120), End, Start("ATTACK", 121), Tag(110, "DAMAGE", 5), End,
            Player("HERO_ENTITY", 10), Tag(120, "ZONE", "HAND"), Tag(120, "ATK", 99), Game("TURN", 3)]);
        Assert.Equal(sameTeam ? 5 : 0, Assert.Single(tracker.Combats).DamageDealt);
        Assert.Contains(sameTeam ? "f WIN 0 5" : "f TIE 0 0", recorder.Events);
        if (sameTeam) Assert.Contains(recorder.Events, e => e.Contains(" P PLAY 1 BG25_011 ", StringComparison.Ordinal));
        AssertPrivateReturn(recorder);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_unidentified_fighters_minion_cannot_reveal_its_hand_after_our_portrait_returns(bool parked)
    {
        var (game, recorder, tracker) = Play([.. HdtSetup(), .. CombatSetup(),
            .. Entity(121, "TB_BaconShop_HERO_08", Me, "PLAY", "HERO", "PLAYER_ID=5"),
            Player("HERO_ENTITY", 121),
            .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Start("ATTACK", 120), End, .. parked ? new[] { Tag(120, "ZONE", "SETASIDE") } : Array.Empty<string>(),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me), Tag(121, "BACON_DUO_TEAM_ID", 1), Player("HERO_ENTITY", 10),
            Tag(120, "ZONE", "HAND"), Tag(120, "ATK", 99), Game("TURN", 3), Tag(120, "ZONE_POSITION", 2)]);
        AssertPrivateReturn(recorder);
        Assert.DoesNotContain("BG25_011", tracker.BuildView(game).Hand);
    }

    private static void AssertPrivateReturn(ReplayRecorder recorder)
    {
        var id = IdOf(recorder.Events, "BG25_011");
        Assert.Contains(recorder.Events, e => e.StartsWith($"M ATTACK {id} ", StringComparison.Ordinal));
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.DoesNotContain(shared.Split('\n'), line => line.Contains(" HAND ", StringComparison.Ordinal)
            && line.Contains(" BG25_011 ", StringComparison.Ordinal));
        Assert.DoesNotContain($"V {id} ATK 99", shared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Forecast_excludes_a_partner_minion_that_returned_to_hand_during_our_leg(bool parked)
    {
        var (game, recorder, tracker) = Play([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            .. parked ? new[] { Tag(120, "ZONE", "SETASIDE") } : Array.Empty<string>(),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me), Tag(120, "ZONE", "HAND"),
            Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), End, Game("TURN", 3)]);
        Assert.DoesNotContain(Assert.Single(tracker.Captures).Capture.Ours.Hand, x => x.CardId == "BG25_011");
        Assert.DoesNotContain("BG25_011", tracker.BuildView(game).Hand);
        Assert.DoesNotContain(recorder.Events, e => e.Contains(" L HAND 1 BG25_011 ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("before")]
    [InlineData("after")]
    [InlineData("none")]
    public void A_handoff_does_not_move_our_previous_attackers_summon_to_the_partner(string park)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), End,
            Start("TRIGGER", 101), .. Entity(123, "BG32_330", Me, "PLAY", "MINION", "ZONE_POSITION=2"), End,
            Start("ATTACK", 123), End, Start("DEATHS", 1), Tag(123, "ZONE", "GRAVEYARD"), Tag(101, "ZONE", "GRAVEYARD"), End,
            .. park == "before" ? new[] { Tag(10, "ZONE", "SETASIDE") } : Array.Empty<string>(),
            .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            .. park == "after" ? new[] { Tag(10, "ZONE", "SETASIDE") } : Array.Empty<string>(),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner), Start("ATTACK", 120), End, Game("TURN", 3)]);
        var id = IdOf(recorder.Events, "BG32_330");
        Assert.Contains(recorder.Events, e => e.StartsWith($"E {id} L PLAY 2 BG32_330 ", StringComparison.Ordinal));
        Assert.Contains(recorder.Events, e => e.StartsWith($"M ATTACK {id} ", StringComparison.Ordinal));
        Assert.Contains(recorder.Events, e => e.Contains(" P PLAY 1 BG25_011 ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("MINION", "BG25_011")]
    [InlineData("SPELL", "BG20_GEM")]
    public void A_card_parked_during_the_partner_leg_does_not_become_a_local_reward(string type, string card)
    {
        var (game, recorder, tracker) = Play([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. Entity(120, card, Me, "SETASIDE", type),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me), Tag(120, "ZONE", "HAND"), Tag(120, "ZONE_POSITION", 2),
            Tag(120, "ATK", 99), Game("TURN", 3), Tag(120, "ZONE_POSITION", 1)]);
        Assert.DoesNotContain(recorder.Events, e => e.Contains($" {card} ", StringComparison.Ordinal));
        Assert.DoesNotContain(card, tracker.BuildView(game).Hand);
    }

    [Theory]
    [InlineData(true, "PLAY")]
    [InlineData(false, "PLAY")]
    [InlineData(true, "SETASIDE")]
    [InlineData(false, "SETASIDE")]
    public void Completing_the_current_portrait_can_open_a_fight_without_phase_tags(bool portraitFirst, string initial)
    {
        var (_, recorder, tracker) = Play([.. HdtSetup(), Game("TURN", 2), Tag(10, "ZONE", "SETASIDE"),
            .. portraitFirst ? new[] { Player("HERO_ENTITY", 121) } : Array.Empty<string>(),
            .. Entity(121, "TB_BaconShop_HERO_08", Me, initial, "HERO", "HEALTH=30", "PLAYER_ID=5", "BACON_DUO_TEAM_ID=1"),
            .. portraitFirst ? Array.Empty<string>() : new[] { Player("HERO_ENTITY", 121) },
            Tag(121, "ZONE", "PLAY"),
            Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4), .. Entity(110, "BG20_HERO_102", Bob, "PLAY", "HERO", "PLAYER_ID=4", "HEALTH=30"),
            .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Start("ATTACK", 120), End, Start("ATTACK", 121), Tag(110, "DAMAGE", 5), End, Game("TURN", 3)]);
        Assert.Equal(5, Assert.Single(tracker.Combats).DamageDealt);
        Assert.Single(recorder.Events, e => e.StartsWith("F ", StringComparison.Ordinal));
        Assert.Contains("f WIN 0 5", recorder.Events);
        Assert.Contains(recorder.Events, e => e.Contains(" P PLAY 1 BG25_011 ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(101, true)]
    [InlineData(130, true)]
    [InlineData(130, false)]
    public void An_unclosed_tavern_block_cannot_claim_the_next_fighters_board(int source, bool steps)
    {
        var setup = CombatSetup();
        // A tavern activation or a play with a choice can lack BLOCK_END.
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. setup.TakeWhile(line => line != Game("TURN", 2)),
            .. Entity(130, "BG26_146", Me, "HAND", "MINION", "ZONE_POSITION=1"),
            Start("PLAY", source), Tag(130, "ZONE", "PLAY"), Tag(130, "ZONE_POSITION", 2),
            .. setup.SkipWhile(line => line != Game("TURN", 2))
                .Where(line => steps || (line != Game("STEP", "MAIN_READY") && line != Game("STEP", "MAIN_START"))),
            Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), End,
            Start("TRIGGER", 101), .. Entity(123, "BG32_330", Me, "PLAY", "MINION", "ZONE_POSITION=3"), End,
            Start("DEATHS", 1), Tag(101, "ZONE", "GRAVEYARD"), Tag(123, "ZONE", "GRAVEYARD"), Tag(130, "ZONE", "GRAVEYARD"), End,
            Tag(10, "ZONE", "SETASIDE"), .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner), Start("ATTACK", 120), End, Game("TURN", 3)]);
        Assert.Contains(recorder.Events, e => e.Contains(" L PLAY 3 BG32_330 ", StringComparison.Ordinal));
        Assert.Contains(recorder.Events, e => e.Contains(" P PLAY 1 BG25_011 ", StringComparison.Ordinal));
        Assert.DoesNotContain(recorder.Events, e => e.Contains(" L PLAY 1 BG25_011 ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("ours", true)]
    [InlineData("partner", false)]
    [InlineData("handoff", false)]
    [InlineData("changed", false)]
    [InlineData("roundtrip", false)]
    [InlineData("transferred", false)]
    [InlineData("minion", true)]
    public void A_reward_created_in_setaside_follows_its_fighter_into_hand(string origin, bool visible)
    {
        var minion = origin == "minion";
        var original = minion ? "BG34_637t" : "BG20_GEM";
        var (game, recorder, tracker) = Play([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. CombatSetup(), Player("BACON_CURRENT_COMBAT_PLAYER_ID", origin == "partner" ? Partner : Me),
            Start("TRIGGER", 101), .. Entity(171, original, Me, "SETASIDE", minion ? "MINION" : "SPELL"),
            .. origin == "changed" ? new[] { "DebugPrintPower() - CHANGE_ENTITY - Updating Entity=171 CardID=BG34_689" } : Array.Empty<string>(),
            .. origin == "transferred" ? new[] { Tag(171, "CONTROLLER", Partner), Tag(171, "CONTROLLER", Me) } : Array.Empty<string>(),
            .. origin is "handoff" or "roundtrip" ? new[] { Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner) } : Array.Empty<string>(),
            .. origin == "roundtrip" ? new[] { Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me) } : Array.Empty<string>(),
            Tag(171, "ZONE", "HAND"), Tag(171, "ZONE_POSITION", 2), End, Game("TURN", 3), Tag(171, "ZONE_POSITION", 1)]);
        var card = origin == "changed" ? "BG34_689" : original;
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.Equal(visible, shared.Split('\n').Any(line => line.Contains(" L HAND ", StringComparison.Ordinal)
            && line.Contains($" {card} ", StringComparison.Ordinal)));
        Assert.Equal(visible, game.VisibleLocalHand(game.Entities[171]));
        // The overlay lists minions only. The replay includes spells too.
        Assert.Equal(visible && minion, tracker.BuildView(game).Hand.Contains(card));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_temporary_golden_form_on_our_board_does_not_change_the_owner_of_a_returned_card(bool transferred)
    {
        var (game, recorder, tracker) = Play([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(171, "BG26_146", Me, "HAND", "MINION", "ZONE_POSITION=1"),
            Start("PLAY", 171), Tag(171, "ZONE", "PLAY"), End, .. CombatSetup(),
            "DebugPrintPower() - CHANGE_ENTITY - Updating Entity=171 CardID=BG26_146_G",
            .. transferred ? new[] { Tag(171, "CONTROLLER", Partner), Tag(171, "CONTROLLER", Me) } : Array.Empty<string>(),
            Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3),
            "DebugPrintPower() - CHANGE_ENTITY - Updating Entity=171 CardID=BG26_146",
            Start("TRIGGER", 171), Tag(171, "ZONE", "HAND"), Tag(171, "ZONE_POSITION", 2), End, Game("TURN", 4)]);
        var frames = BattlegroundsMatchReplay.Parse(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()))!.Frames;
        Assert.Contains(recorder.Events, e => e.Contains(" L PLAY 1 BG26_146_G ", StringComparison.Ordinal));
        Assert.Equal(!transferred, frames.Any(f => f.Cards.Any(c => c is { CardId: "BG26_146", Side: 'L', Zone: "HAND", Position: 2 })));
        Assert.Equal(!transferred, tracker.BuildView(game).Hand.Contains("BG26_146"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_minion_swapped_to_the_tavern_can_be_bought_back_in_either_tag_order(bool handFirst)
    {
        var (game, recorder, tracker) = Play([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(171, "BG26_146", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Start("PLAY", 11), Tag(11, "CARD_TARGET", 171), Tag(171, "CONTROLLER", Bob),
            Tag(171, "ZONE_POSITION", 2), Tag(51, "CONTROLLER", Me), End,
            Start("PLAY", 40), Tag(40, "CARD_TARGET", 171),
            .. handFirst ? new[] { Tag(171, "ZONE", "HAND"), Tag(171, "CONTROLLER", Me) }
                : new[] { Tag(171, "CONTROLLER", Me), Tag(171, "ZONE", "HAND") },
            Tag(171, "ZONE_POSITION", 1), End, Game("TURN", 2)]);
        Assert.Contains("BG26_146", tracker.BuildView(game).Hand);
        var text = recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData());
        var shared = ReplayUpload.Prepare(text, CardDb.Empty);
        Assert.NotNull(shared);
        var buy = Assert.Single(BattlegroundsMatchReplay.Parse(shared)!.Frames, frame => frame.Kind == MatchStepKind.Buy);
        Assert.Contains(buy.Cards, c => c is { CardId: "BG26_146", Side: 'L', Zone: "HAND", Position: 1 });
        Assert.DoesNotContain("M RECEIVE ", shared, StringComparison.Ordinal);
    }

    [Fact]
    public void A_partner_minion_moving_between_boards_is_not_a_purchase()
    {
        var (game, recorder, tracker) = Play([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(171, "BG26_146", Partner, "HAND", "MINION"),
            Tag(171, "ZONE", "PLAY"), Tag(171, "CONTROLLER", Me), Tag(171, "ZONE", "HAND"), Game("TURN", 2)]);
        Assert.DoesNotContain("BG26_146", tracker.BuildView(game).Hand);
        Assert.DoesNotContain(recorder.Events, e => e.Contains(" L HAND ", StringComparison.Ordinal)
            && e.Contains(" BG26_146 ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("PLAY", true)]
    [InlineData("TRIGGER", false)]
    public void Only_a_confirmed_local_tavern_play_allows_the_card_to_return_to_our_hand(string action, bool played)
    {
        string[] lines = [.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner), Game("TURN", 2),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner), .. Entity(122, "BG25_011", Me, "HAND", "MINION"),
            Game("TURN", 3), Tag(122, "ZONE_POSITION", 1), Start(action, 122), Tag(122, "ZONE", "PLAY"), End,
            Start("TRIGGER", 122), Tag(122, "ZONE", "HAND"), Tag(122, "ZONE_POSITION", 2), End, Game("TURN", 4)];
        var (game, recorder, tracker) = Play(lines);
        var frames = BattlegroundsMatchReplay.Parse(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()))!.Frames;
        // The hand entry and its final slot can be separate E and Z lines in the same step.
        Assert.Equal(played, frames.Any(f => f.Cards.Any(c => c is { CardId: "BG25_011", Side: 'L', Zone: "HAND", Position: 2 })));
        Assert.DoesNotContain(recorder.Events.TakeWhile(e => !e.StartsWith("M PLAY ", StringComparison.Ordinal)),
            e => e.Contains(" L HAND ", StringComparison.Ordinal) && e.Contains(" BG25_011 ", StringComparison.Ordinal));
        Assert.Equal(played, tracker.BuildView(game).Hand.Contains("BG25_011"));

        // The overlay also runs with recording disabled.
        var parser = new PowerParser(new DateOnly(2026, 12, 21));
        var standalone = new BattlegroundsTracker();
        parser.AddListener(standalone);
        foreach (var line in lines) parser.Feed("D 12:30:00.0000000 GameState." + line);
        parser.Flush();
        Assert.Equal(played, standalone.BuildView(parser.Game!).Hand.Contains("BG25_011"));
    }
}
