using System.Globalization;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Hearthstone;
using Logix.Power;

namespace Hearthpulse.Tests;

/// <summary>The look for new games before a kept log is read again dates each game exactly as the parser does.</summary>
public sealed class PowerLogGamesTests : IDisposable
{
    private static readonly DateTime Start = new(2026, 12, 1, 22, 0, 0);

    private readonly string _file = Path.Combine(Path.GetTempPath(), $"hp-games-{Guid.NewGuid():N}.log");

    public void Dispose() => File.Delete(_file);

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r\n", false)]
    public void Only_a_game_begun_after_the_saved_one_is_new(string newLine, bool closed = true)
    {
        var game = new DateTime(2026, 12, 1, 22, 30, 15).AddTicks(1234567);
        Write(newLine, closed, "D 22:30:15.1234567 GameState.DebugPrintPower() - CREATE_GAME");

        Assert.True(PowerLogGames.AnyAfter(_file, Start, game.AddTicks(-1)));
        Assert.False(PowerLogGames.AnyAfter(_file, Start, game));
    }

    [Fact]
    public void A_game_after_midnight_is_dated_the_next_day()
    {
        Write("\n", true,
            "D 23:59:59.0000000 GameState.DebugPrintPower() -     TAG_CHANGE Entity=GameEntity tag=TURN value=1",
            "D 00:10:00.0000000 GameState.DebugPrintPower() - CREATE_GAME");

        Assert.True(PowerLogGames.AnyAfter(_file, Start, new DateTime(2026, 12, 2, 0, 9, 0)));
        Assert.False(PowerLogGames.AnyAfter(_file, Start, new DateTime(2026, 12, 2, 0, 10, 0)));
    }

    [Fact]
    public void Other_lines_move_neither_the_clock_nor_the_answer()
    {
        // The late copy of a game's lines, a line that is no log line, an empty one, and one cut across two reads.
        Write("\n", true,
            "D 23:00:00.0000000 GameState.DebugPrintPower() - CREATE_GAME",
            "D 01:00:00.0000000 PowerTaskList.DebugPrintPower() -     CREATE_GAME",
            "", "CREATE_GAME", "D 23:00:01.0000000 GameState.DebugPrintPower() - " + new string('x', 40_000),
            "D 23:00:02.0000000 GameState.DebugPrintPower() - " + new string('y', 40_000));

        Assert.False(PowerLogGames.AnyAfter(_file, Start, new DateTime(2026, 12, 1, 23, 0, 0)));
    }

    [Fact]
    public void A_log_it_cannot_follow_is_left_to_the_parser()
    {
        Write("\n", true, new string('x', 200_000));
        Assert.True(PowerLogGames.AnyAfter(_file, Start, DateTime.MaxValue));
    }

    /// <summary>Every kept log (read only): the last game the parser finds is the last one this finds, to the tick.</summary>
    [RealLogsFact]
    public void Kept_logs_give_the_parsers_last_game()
    {
        var logs = 0;
        foreach (var session in Directory.GetDirectories(RealLogTests.LogRoot))
        {
            var path = Path.Combine(session, "Power.log");
            if (!File.Exists(path) || HearthstoneInstall.SessionStart(session) is not { } start)
            {
                continue;
            }

            var games = new Starts();
            var parser = new PowerParser(start);
            parser.AddListener(games);
            foreach (var line in File.ReadLines(path))
            {
                parser.Feed(line);
            }

            if (games.Last is { } last)
            {
                logs++;
                Assert.True(PowerLogGames.AnyAfter(path, start, last.AddTicks(-1)), $"{session}: {last.ToString("O", CultureInfo.InvariantCulture)}");
                Assert.False(PowerLogGames.AnyAfter(path, start, last), session);
            }
        }

        Assert.NotEqual(0, logs);
    }

    private void Write(string newLine, bool closed, params string[] lines) =>
        File.WriteAllText(_file, string.Join(newLine, lines) + (closed ? newLine : ""));

    private sealed class Starts : IPowerListener
    {
        public DateTime? Last { get; private set; }

        public void OnGameStarted(GameState game) => Last = game.StartedAt;
    }
}
