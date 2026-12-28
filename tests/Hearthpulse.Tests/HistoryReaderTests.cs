using Hearthpulse.Core.Data;
using Microsoft.Data.Sqlite;

namespace Hearthpulse.Tests;

public sealed class HistoryReaderTests
{
    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void History_and_statistics_round_trip_the_time_kind_and_fractional_seconds(DateTimeKind kind)
    {
        var history = HistoryStore.InMemory();
        var start = new DateTime(2026, 6, 12, 12, 30, 0, kind).AddTicks(1234567);
        var end = start.AddMinutes(7).AddTicks(8);
        Assert.True(history.Add(new GameRecord
        {
            Key = "one", Mode = "Battlegrounds", StartedAt = start, EndedAt = end, RatingAfter = 6123,
        }));

        var game = Assert.Single(history.Recent());
        Assert.Equal(start, game.StartedAt);
        Assert.Equal(kind, game.StartedAt.Kind);
        Assert.Equal(end, game.EndedAt);
        Assert.Equal(kind, game.EndedAt.Kind);
        var point = Assert.Single(history.RatingHistory());
        Assert.Equal(end, point.At);
        Assert.Equal(kind, point.At.Kind);
    }

    [Theory]
    [InlineData("UTF-8")]
    [InlineData("UTF-16le")]
    public void Older_dates_and_unicode_deck_names_survive_a_history_read(string encoding)
    {
        var dir = TestDataFolder.Scratch("hp-history-encoding");
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "games.db");
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA encoding = '{encoding}'; CREATE TABLE legacy (id INTEGER);";
            command.ExecuteNonQuery();
            var history = new HistoryStore(path);
            var start = new DateTime(2026, 1, 25, 16, 0, 0, DateTimeKind.Utc);
            var game = new GameRecord
            {
                Key = "old", Mode = "Ranked", DeckName = "Лёд 🧊 冰", StartedAt = start, EndedAt = start.AddMinutes(9),
                DeckCode = new string('a', 256), PlayerClass = "MAGE", Result = "Win",
            };
            Assert.True(history.Add(game));
            Assert.True(history.Add(game with { Key = "broken" }));
            command.CommandText = """
                UPDATE games SET started_at = '2026-01-25 16:00:00Z' WHERE game_key = 'old';
                UPDATE games SET started_at = '2026-01-25T16:00:00.0000000Zbad' WHERE game_key = 'broken';
                """;
            command.ExecuteNonQuery();

            var read = Assert.Single(history.WithDecks());
            Assert.Equal(game.DeckName, read.DeckName);
            Assert.Equal(game.DeckCode, read.DeckCode);
            Assert.Equal(start, read.StartedAt);
            Assert.Equal(DateTimeKind.Utc, read.StartedAt.Kind);
            Assert.Equal(game.EndedAt, read.EndedAt);
            Assert.Equal(game.DeckName, Assert.Single(history.DeckStats()).DeckName);
        }
        finally
        {
            TestDataFolder.TryDelete(dir);
        }
    }

    [Fact]
    public void History_shares_repeated_labels_within_one_snapshot_without_merging_distinct_deck_codes()
    {
        var dir = TestDataFolder.Scratch("hp-repeated-labels");
        try
        {
            Directory.CreateDirectory(dir);
            var history = TestHistory.At(Path.Combine(dir, "games.db"));
            var start = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
            var game = new GameRecord
            {
                StartedAt = start, EndedAt = start.AddMinutes(8),
                Key = "one", Mode = "Ranked", DeckName = "Колода", PlayerClass = "MAGE", DeckCode = "AAAbc==",
            };
            Assert.True(history.Add(game));
            Assert.True(history.Add(game with { Key = "two" }));
            Assert.True(history.Add(game with { Key = "three", DeckCode = "AAABC==" }));
            Assert.True(history.Add(game with { Key = "four", DeckCode = null }));

            var games = history.WithDecks().ToDictionary(g => g.Key);
            Assert.Equal(game.DeckCode, games["one"].DeckCode);
            Assert.Same(games["one"].DeckCode, games["two"].DeckCode);
            Assert.Same(games["one"].PlayerClass, games["three"].PlayerClass);
            Assert.Same(games["one"].DeckName, games["four"].DeckName);
            Assert.Equal("AAABC==", games["three"].DeckCode);
            Assert.Null(games["four"].DeckCode);
            Assert.NotSame(games["one"].DeckCode, history.WithDecks().Single(g => g.Key == "one").DeckCode);
        }
        finally
        {
            TestDataFolder.TryDelete(dir);
        }
    }

    [Fact]
    public void Summaries_skip_unreadable_rows_without_copying_boards_or_combat_logs()
    {
        var dir = TestDataFolder.Scratch("hp-stat-columns");
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "games.db");
            var history = TestHistory.At(path);
            var start = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
            var payload = new string('x', 128 * 1024);
            var bg = new GameRecord
            {
                Key = "solo", Mode = "Battlegrounds", StartedAt = start, EndedAt = start.AddMinutes(12),
                HeroCardId = "skin", Placement = 2, RatingBefore = 6500, RatingAfter = 6530,
                CombatResults = payload, FinalBoard = payload, CombatOdds = payload,
            };
            var deck = bg with
            {
                Key = "deck", Mode = "Ranked", DeckName = "Test", DeckCode = null, PlayerClass = "MAGE", Result = "Win",
            };
            Assert.True(history.Add(bg));
            Assert.True(history.Add(deck));
            Assert.True(history.Add(bg with { Key = "badDate" }));
            Assert.True(history.Add(deck with { Key = "badBuild" }));
            using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE games SET started_at = 'bad' WHERE game_key = 'badDate'; UPDATE games SET build = 5000000000 WHERE game_key = 'badBuild';";
                command.ExecuteNonQuery();
            }

            Assert.Equal(2, history.Recent().Count);
            Assert.Equal(new DeckAggregate("Test", null, "MAGE", 1, 1, 0, start), Assert.Single(history.DeckStats()));
            Assert.Equal(new RatingPoint(bg.EndedAt, 6530, 6500), Assert.Single(history.RatingHistory()));
            Assert.Equal(new HeroAggregate("base", 1, 2, 1, 0, 30), Assert.Single(history.HeroStats(_ => "base")));
            var before = GC.GetAllocatedBytesForCurrentThread();
            _ = history.HeroStats(id => id);
            var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(bytes < 128 * 1024, $"Allocated {bytes} bytes");
        }
        finally
        {
            TestDataFolder.TryDelete(dir);
        }
    }

    [Fact]
    public void Full_list_and_upload_rows_keep_their_own_column_order_after_migration()
    {
        var dir = TestDataFolder.Scratch("hp-column-order");
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "games.db");
            var history = TestHistory.At(path);
            // Put a nullable column last, as in a database upgraded in a different order.
            using (var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString()))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "ALTER TABLE games DROP COLUMN mulligan; ALTER TABLE games ADD COLUMN mulligan TEXT NULL;";
                command.ExecuteNonQuery();
            }

            var start = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);
            var expected = Enumerable.Range(1, 8).Select(i => new GameRecord
            {
                Id = i, Key = $"game-{i}", StartedAt = start.AddHours(i), EndedAt = start.AddHours(i).AddMinutes(8),
                Mode = "Ranked", DeckId = i % 2 == 0 ? 5000000000L + i : null, WentFirst = i % 2 == 0,
                Mulligan = $"m{i}", CardsDrawn = $"d{i}", CardsPlayed = $"p{i}", OpponentCards = $"o{i}",
                OpponentArchetype = $"other{i}", DeckArchetype = $"own{i}", Replay = $"file{i}", Build = 123 + i,
            }).ToArray();
            foreach (var game in expected) Assert.True(history.Add(game));

            var recent = history.Recent();
            Assert.Equal(8, recent.Count);
            Assert.Equal(expected.Reverse().Select(g => g with
            {
                Mulligan = null, CardsDrawn = null, CardsPlayed = null, OpponentCards = null, OpponentArchetype = null,
            }), recent);
            Assert.Equal(expected.Reverse(), history.WithCards(recent));
            var selected = history.WithCards(recent, g => g.WentFirst == true);
            Assert.Equal(recent.Select(g => g.WentFirst == true ? expected.Single(e => e.Key == g.Key) : g), selected);
            Assert.Same(recent, history.WithCards(recent, _ => false));
            Assert.Equal(expected.Select(g => g with { CardsDrawn = null, CardsPlayed = null }), history.PageForUpload(0, 20));
        }
        finally
        {
            TestDataFolder.TryDelete(dir);
        }
    }
}
