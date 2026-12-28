using Hearthpulse.Core.Data;
using Microsoft.Data.Sqlite;

namespace Hearthpulse.Tests;

public sealed class HistoryReaderTests
{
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
            Assert.Equal(expected.Select(g => g with { CardsDrawn = null, CardsPlayed = null }), history.PageForUpload(0, 20));
        }
        finally
        {
            TestDataFolder.TryDelete(dir);
        }
    }
}
