using System.Globalization;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Replay;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

/// <summary>
/// What the 3D player (Prometeusz) needed from a Battlegrounds replay: the finisher of the hero that ends a combat, the
/// result of a Duos log without play states and the partner's hero (<c>docs/match-replay.md</c>, "Finishers, the Duos
/// end and the partner's hero").
/// </summary>
public sealed class ReplayBattlegroundsDetailsTests
{
    private const string Finisher = "BATTLEGROUNDS_FAVORITE_FINISHER";
    private const int Partner = 5;

    [Theory]
    [InlineData(true, 100)]
    [InlineData(false, 86)]
    public void The_hero_that_ends_a_combat_names_its_finisher(bool win, int finisher)
    {
        // Hearthstone_2026_12_20_18_16_01/Power.log: our hero has TAG_CHANGE Entity=94 tag=BATTLEGROUNDS_FAVORITE_FINISHER
        // value=100 (line 530); a combat copy gets its player's on creation (line 10830, 86) and 0 after its strike.
        var (game, recorder, tracker) = Play([.. Setup, Tag(10, Finisher, 100), .. CombatSetup(), Tag(110, Finisher, 86), .. Fight(win), Tag(110, Finisher, 0)]);
        var turn = int.Parse(recorder.Events.First(e => e.StartsWith("F ", StringComparison.Ordinal)).Split(' ')[1], CultureInfo.InvariantCulture);

        Assert.Equal([new ReplayFinisher(turn, finisher)], recorder.Battlegrounds.Finishers);
        var summary = ReplayCapture.Summary(new GameRecord { Key = "finisher", Mode = "Battlegrounds" }, recorder.Battlegrounds, tracker, game);
        Assert.Equal(100, summary.FinisherId);
        Assert.Equal([new ReplayFinisher(turn, finisher)], summary.Finishers);
        Assert.Null(summary.PartnerHeroCardId);
    }

    [Fact]
    public void A_combat_without_a_strike_names_no_finisher()
    {
        var (game, recorder, tracker) = Play([.. Setup, .. CombatSetup(), Tag(110, Finisher, 86),
            Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3), Game("STEP", "MAIN_READY"), Game("BACON_IN_COMBAT_PHASE", 0)]);

        var summary = ReplayCapture.Summary(new GameRecord { Key = "tie", Mode = "Battlegrounds" }, recorder.Battlegrounds, tracker, game);
        Assert.Null(summary.Finishers);
        Assert.Null(summary.FinisherId);
    }

    [Fact]
    public void Finishers_pass_the_import_and_broken_ones_do_not()
    {
        var header = new ReplayHeader
        {
            Summary = new ReplaySummary
            {
                Mode = "Battlegrounds", FinisherId = 100, PartnerHeroCardId = "TB_BaconShop_HERO_08",
                Finishers = [new(1, 86), null!, new(2, 0), new(1000, 5), new(3, 100)],
            },
        };

        var upload = ReplayUpload.Prepare(ReplayFile.WriteBattlegrounds(header, new BattlegroundsReplayData(), ["T 1 0"]), CardDb.Empty);

        Assert.NotNull(upload);
        var saved = ReplayFile.Read(upload)!.Value.Header.Summary!;
        Assert.Equal(100, saved.FinisherId);
        Assert.Equal([new ReplayFinisher(1, 86), new ReplayFinisher(3, 100)], saved.Finishers);
        Assert.Equal("TB_BaconShop_HERO_08", saved.PartnerHeroCardId);
    }

    [Fact]
    public void A_duos_log_without_play_states_ends_with_our_place_and_names_the_partners_hero()
    {
        // The anonymized Duos logs of the beta check (b253216_duos.power.log) have no PLAYSTATE: they end with the places
        // (line 22469: TAG_CHANGE Entity=218 tag=PLAYER_LEADERBOARD_PLACE value=4) and STATE COMPLETE (line 22480). The
        // player entity names the partner's lobby slot: tag=BACON_DUO_TEAMMATE_PLAYER_ID value=1 (line 13).
        var (game, recorder, tracker) = Play([.. DuosReplayTests.DuosBodies(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(22, "TB_BaconShop_HERO_08", Partner, "SETASIDE", "HERO", "PLAYER_ID=5", "HEALTH=30", "PLAYER_LEADERBOARD_PLACE=3"),
            Tag(10, "PLAYER_LEADERBOARD_PLACE", 2), Tag(22, "PLAYER_LEADERBOARD_PLACE", 2),
            Game("STATE", "COMPLETE"),
        ]);

        Assert.Equal("R 2", recorder.Events[^1]);
        Assert.Contains("L 5 - TB_BaconShop_HERO_08 2 30 0 0", recorder.Events);
        var summary = ReplayCapture.Summary(new GameRecord { Key = "duos", Mode = "Duos" }, recorder.Battlegrounds, tracker, game);
        Assert.Equal("TB_BaconShop_HERO_08", summary.PartnerHeroCardId);
    }

    [Fact]
    public void A_duos_game_cut_off_before_its_end_stays_open()
    {
        var (game, recorder, tracker) = Play([.. DuosReplayTests.DuosBodies(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            Tag(10, "PLAYER_LEADERBOARD_PLACE", 2)]);

        Assert.DoesNotContain(recorder.Events, e => e.StartsWith("R ", StringComparison.Ordinal));
        Assert.DoesNotContain("\nR ", recorder.Battlegrounds.Text(new ReplayHeader(), new BattlegroundsReplayData()), StringComparison.Ordinal);
        Assert.Null(ReplayCapture.Summary(new GameRecord { Key = "cut", Mode = "Duos" }, recorder.Battlegrounds, tracker, game).PartnerHeroCardId);
    }
}
