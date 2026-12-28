using Hearthpulse.Core.Data;
using Hearthpulse.Core.Stats;

namespace Hearthpulse.Tests;

/// <summary>The two Arenas (owner, 2026-11-07): told apart by the logged game type, never mixed in one run.</summary>
public sealed class ArenaKindTests
{
    private static readonly DateTime Start = new(2026, 11, 7, 18, 0, 0);

    private static int _key;

    private static GameRecord Game(int minutes, string result, string gameType = "GT_ARENA", string playerClass = "MAGE") => new()
    {
        Key = "a" + Interlocked.Increment(ref _key),
        StartedAt = Start.AddMinutes(minutes),
        EndedAt = Start.AddMinutes(minutes + 8),
        Mode = "Arena",
        GameType = gameType,
        Result = result,
        PlayerClass = playerClass,
    };

    [Theory]
    [InlineData("GT_UNDERGROUND_ARENA", ArenaKind.Underground)]
    [InlineData("GT_ARENA", ArenaKind.Arena)]
    [InlineData("", ArenaKind.Arena)]
    public void The_game_type_tells_the_arena(string gameType, ArenaKind kind)
    {
        Assert.Equal(kind, ArenaStats.KindOf(Game(0, "Win", gameType)));
        Assert.True(ArenaStats.Is(Game(0, "Win", gameType), kind));
        Assert.False(ArenaStats.Is(Game(0, "Win", gameType) with { Mode = "Ranked" }, kind));
    }

    [Fact]
    public void Runs_of_the_two_arenas_never_mix_even_without_deck_ids()
    {
        GameRecord[] games =
        [
            Game(0, "Win"),
            Game(10, "Win", "GT_UNDERGROUND_ARENA"),
            Game(20, "Loss"),
            Game(30, "Loss", "GT_UNDERGROUND_ARENA"),
        ];

        var runs = ArenaStats.Runs(games);

        Assert.Equal(4, runs.Count);
        Assert.Equal([ArenaKind.Arena, ArenaKind.Underground, ArenaKind.Arena, ArenaKind.Underground], runs.Select(r => r.Kind));
    }

    [Theory]
    [InlineData("GT_ARENA", "Win", 5)]
    [InlineData("GT_ARENA", "Loss", 2)]
    [InlineData("GT_UNDERGROUND_ARENA", "Win", 12)]
    [InlineData("GT_UNDERGROUND_ARENA", "Loss", 3)]
    public void The_limit_ends_a_run_even_when_the_next_has_the_same_class_and_no_deck_id(string type, string result, int limit)
    {
        var games = Enumerable.Range(0, limit + 1).Select(i => Game(i * 10, result, type)).ToList();
        Assert.False(Assert.Single(ArenaStats.Runs(games.Take(limit - 1))).Finished);
        var runs = ArenaStats.Runs(games);
        Assert.Equal(2, runs.Count);
        Assert.True(runs[0].Finished);
        Assert.Equal(limit, runs[0].Games.Count);
        Assert.False(runs[1].Finished);
        Assert.Same(games[^1], Assert.Single(runs[1].Games));
    }

    [Theory]
    [InlineData("Win", 12)]
    [InlineData("Loss", 3)]
    public void Imported_games_keep_the_original_limits_and_the_update_starts_a_new_run(string result, int limit)
    {
        var day = new DateTime(2025, 6, 1, 12, 0, 0);
        var games = Enumerable.Range(0, limit).Select(i => Game(i, result) with
        {
            StartedAt = day.AddMinutes(i * 10),
            EndedAt = day.AddMinutes((i * 10) + 8),
        }).ToList();
        Assert.True(Assert.Single(ArenaStats.Runs(games)).Finished);
        var next = Game(0, "Win") with { StartedAt = day.AddDays(1), EndedAt = day.AddDays(1).AddMinutes(8) };
        var runs = ArenaStats.Runs(games.Take(limit - 1).Append(next));
        Assert.Equal(2, runs.Count);
        Assert.All(runs, run => Assert.False(run.Finished));
        Assert.Equal((5, 2), ArenaStats.Limits(next));
    }
}
