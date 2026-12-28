namespace Hearthpulse.Core.Data;

/// <summary>One game's position and its immediate neighbours, in History order.</summary>
public sealed record GameNeighbours(GameRecord? Older, GameRecord? Newer, int Position, int Total);

public sealed partial class HistoryStore
{
    /// <summary>For games outside the filtered list. Use the stored timestamp and row id, including ties on imports.</summary>
    public GameNeighbours Neighbours(string key, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = """
                SELECT started_at, id,
                    (SELECT count(*) FROM games g WHERE (g.started_at, g.id) > (target.started_at, target.id)),
                    (SELECT count(*) FROM games)
                FROM games target WHERE game_key = $key;
                """;
            command.Parameters.AddWithValue("$key", key);
            using var reader = command.ExecuteReader();
            if (!reader.Read())
            {
                return new GameNeighbours(null, null, 0, 0);
            }

            var started = reader.GetString(0);
            var id = reader.GetInt64(1);
            var position = reader.GetInt32(2) + 1;
            var total = reader.GetInt32(3);
            reader.Close();

            // Stream until the first readable neighbour so a damaged row does not disable a button.
            GameRecord? Next(string order) => Query(ListSelect + " WHERE (started_at, id) " + order, p =>
            {
                p.AddWithValue("$started", started);
                p.AddWithValue("$id", id);
            }, maxValid: 1, cancellationToken: cancellationToken).FirstOrDefault();

            return new GameNeighbours(
                position < total ? Next("< ($started, $id) ORDER BY started_at DESC, id DESC;") : null,
                position > 1 ? Next("> ($started, $id) ORDER BY started_at, id;") : null,
                position, total);
        }
    }
}
