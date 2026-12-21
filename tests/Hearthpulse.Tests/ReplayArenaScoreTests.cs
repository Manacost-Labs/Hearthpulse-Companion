using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// An Arena game's replay names the run's score before and after the game (<c>docs/match-replay.md</c>, "Data for the
/// 3D player"), with runs split as My Stats splits them.
/// </summary>
public sealed class ReplayArenaScoreTests : IDisposable
{
    private readonly ReplayStore _store = new(Path.Combine(Path.GetTempPath(), $"hp-replay-arena-{Guid.NewGuid():N}")) { AutoPrune = false };

    public void Dispose()
    {
        if (Directory.Exists(_store.Directory))
        {
            Directory.Delete(_store.Directory, recursive: true);
        }
    }

    [Fact]
    public void An_arena_game_carries_the_runs_score_before_and_after_it()
    {
        GameRecord[] saved = [Game("a", 0, "Win"), Game("b", 10, "Loss"), Game("c", 20, "Win")];

        Assert.Equal(new ReplayArenaScore(2, 1, 2, 2), ReplayCapture.ArenaScore(Game("d", 30, "Loss"), saved));
    }

    [Fact]
    public void Another_deck_starts_another_run_and_a_later_game_does_not_count()
    {
        GameRecord[] saved = [Game("a", 0, "Win"), Game("b", 10, "Loss"), Game("later", 40, "Win", deck: 8)];

        Assert.Equal(new ReplayArenaScore(0, 0, 1, 0), ReplayCapture.ArenaScore(Game("d", 30, "Win", deck: 8), saved));
    }

    [Fact]
    public void The_saved_row_of_the_same_game_is_not_counted_twice()
    {
        GameRecord[] saved = [Game("a", 0, "Win"), Game("d", 30, "Win")];

        Assert.Equal(new ReplayArenaScore(1, 0, 2, 0), ReplayCapture.ArenaScore(Game("d", 30, "Win"), saved));
    }

    [Fact]
    public void Other_games_and_a_game_without_the_earlier_ones_have_no_score()
    {
        Assert.Null(ReplayCapture.ArenaScore(Game("d", 30, "Win") with { Mode = "Ranked" }, []));
        Assert.Null(ReplayCapture.ArenaScore(Game("d", 30, "Win"), null));
    }

    [Fact]
    public void The_replay_of_an_arena_game_has_the_score_in_its_summary()
    {
        var parser = new PowerParser(new DateOnly(2026, 12, 20));
        var recorder = new ReplayRecorder();
        parser.AddListener(recorder);
        ReplayRecorderTests.Feed(parser, ReplayRecorderTests.Setup.Select(l => l.Replace("GT_RANKED", "GT_ARENA", StringComparison.Ordinal)));
        parser.Flush();

        var saved = ReplayCapture.Attach(Game("d", 30, "Win"), parser.Game!, recorder, new BattlegroundsTracker(), _store,
            arenaGames: [Game("a", 0, "Win"), Game("b", 10, "Loss")]);
        var summary = ReplayFile.Read(_store.Load(saved.Replay)!)!.Value.Header.Summary!;

        Assert.Equal(new ReplayArenaScore(1, 1, 2, 1), summary.Arena);
        Assert.True(summary.PlayDetails);
    }

    [Fact]
    public void The_import_keeps_a_score_that_adds_up_and_drops_one_that_does_not()
    {
        static string Import(ReplayArenaScore score) =>
            ReplayImport.Sanitize(ReplayFile.Write(new ReplayHeader { Summary = new ReplaySummary { Mode = "Arena", Arena = score } }, ["T 1 L 0"]), CardDb.Empty, out _)!;

        Assert.Contains("\"arena\":{\"winsBefore\":2,\"lossesBefore\":1,\"winsAfter\":3,\"lossesAfter\":1}", Import(new(2, 1, 3, 1)), StringComparison.Ordinal);
        Assert.DoesNotContain("\"arena\"", Import(new(2, 1, 4, 1)), StringComparison.Ordinal);
        Assert.DoesNotContain("\"arena\"", Import(new(13, 0, 13, 1)), StringComparison.Ordinal);
        Assert.DoesNotContain("\"arena\"", Import(new(2, 1, 1, 2)), StringComparison.Ordinal);
    }

    private static GameRecord Game(string key, int minute, string result, long deck = 7) => new()
    {
        Key = key,
        Mode = "Arena",
        GameType = "GT_ARENA",
        PlayerClass = "MAGE",
        HeroCardId = "HERO_08",
        DeckId = deck,
        Result = result,
        StartedAt = new DateTime(2026, 12, 20, 12, minute, 0),
        EndedAt = new DateTime(2026, 12, 20, 12, minute + 9, 0),
    };
}
