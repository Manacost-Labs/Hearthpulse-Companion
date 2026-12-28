using Hearthpulse.Core.Data;
using Microsoft.Data.Sqlite;

namespace Hearthpulse.Tests;

public sealed class HistorySchemaTests
{
    [Fact]
    public void Schema_creation_commits_once_or_leaves_the_existing_tables_alone()
    {
        var dir = TestDataFolder.Scratch("hp-schema");
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "games.db");
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            // The family index needs family_id. Fail after games and its additional columns have been created.
            command.CommandText = "CREATE TABLE deck_family_members (old_key TEXT);";
            command.ExecuteNonQuery();
            var error = Assert.Throws<SqliteException>(() => new HistoryStore(path));
            Assert.Equal(1, error.SqliteErrorCode);

            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%';";
            Assert.Equal(1L, command.ExecuteScalar());
            command.CommandText = "DROP TABLE deck_family_members;";
            command.ExecuteNonQuery();

            var history = new HistoryStore(path);
            Assert.True(history.Add(new GameRecord { Key = "one", StartedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc) }));
            Assert.Equal(1, new HistoryStore(path).GameCount());
        }
        finally
        {
            TestDataFolder.TryDelete(dir);
        }
    }
}
