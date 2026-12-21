namespace Hearthpulse.Core.Data;

public sealed partial class HistoryStore
{
    internal bool ReplaysRepaired()
    {
        lock (_gate)
        {
            using var connection = Open();
            Execute(connection, "CREATE TABLE IF NOT EXISTS history_repairs (name TEXT PRIMARY KEY);");
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT 1 FROM history_repairs WHERE name = 'opening_heroes_and_replays';";
            return command.ExecuteScalar() is not null;
        }
    }

    internal void ApplyReplayRepairs(IEnumerable<GameRecord> fixes)
    {
        var changed = false;
        lock (_gate)
        {
            using var connection = Open();
            using var transaction = connection.BeginTransaction();
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                UPDATE games SET hero = $hero, opponent_hero = $other,
                    player_class = $class, opponent_class = $opponent, replay = COALESCE($file, replay)
                WHERE game_key = $key;
                """;
            foreach (var row in fixes)
            {
                command.Parameters.Clear();
                command.Parameters.AddWithValue("$key", row.Key);
                command.Parameters.AddWithValue("$hero", row.HeroCardId);
                command.Parameters.AddWithValue("$other", row.OpponentHeroCardId);
                command.Parameters.AddWithValue("$class", row.PlayerClass);
                command.Parameters.AddWithValue("$opponent", row.OpponentClass);
                command.Parameters.AddWithValue("$file", (object?)row.Replay ?? DBNull.Value);
                changed |= command.ExecuteNonQuery() > 0;
            }

            command.CommandText = "INSERT OR IGNORE INTO history_repairs VALUES ('opening_heroes_and_replays');";
            command.ExecuteNonQuery();
            transaction.Commit();
        }

        if (changed) Changed?.Invoke();
    }
}
