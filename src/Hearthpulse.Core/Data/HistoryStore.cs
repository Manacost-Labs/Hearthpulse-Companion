using System.Buffers.Text;
using System.Globalization;
using System.Text;
using Hearthpulse.Core.Memory;
using Microsoft.Data.Sqlite;

namespace Hearthpulse.Core.Data;

/// <summary>Local game history in SQLite.</summary>
public sealed partial class HistoryStore
{
    private readonly string _connectionString;
    private readonly Lock _gate = new();

    public HistoryStore(string path)
    {
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, Cache = SqliteCacheMode.Shared }.ToString();
        try
        {
            CreateSchema();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is SqliteCorrupt or SqliteNotADatabase && File.Exists(path))
        {
            // A file that is not a database (a broken disk, a truncated copy) stopped the app at every start: it is kept
            // next to the new one, and the history starts again.
            SqliteConnection.ClearAllPools();
            var aside = string.Create(CultureInfo.InvariantCulture, $"{path}.broken-{DateTime.UtcNow:yyyyMMddHHmmss}");
            File.Move(path, aside);
            foreach (var journal in new[] { "-wal", "-shm", "-journal" }.Where(j => File.Exists(path + j)))
            {
                File.Move(path + journal, aside + journal);
            }

            Diag.Error($"The history could not be read and was put aside as {Path.GetFileName(aside)}; a new one is started", ex);
            CreateSchema();
        }
    }

    /// <summary>
    /// Loads SQLite's native library and runs the provider's first connection and statement on the thread pool, so that
    /// opening the history later on the UI thread does not pay for them. Hosts call it first thing at start-up, before the
    /// settings and the theme (docs/perf-architecture-audit.md, stage 17). A failure is only logged: the history's own
    /// open meets it again and reports it.
    /// </summary>
    public static void Prewarm() =>
        Task.Run(static () =>
        {
            using var connection = new SqliteConnection("Data Source=:memory:");
            connection.Open();
            Execute(connection, "CREATE TABLE IF NOT EXISTS prewarm (x INTEGER)");
        }).Forget("SQLite prewarm");

    /// <summary>
    /// The open connections that keep test histories alive (<see cref="InMemory"/>): a shared in-memory database lives
    /// while one connection to it is open, and pooled ones may be cleared at any time.
    /// </summary>
    private static readonly System.Collections.Concurrent.ConcurrentBag<SqliteConnection> MemoryKeepers = [];

    private HistoryStore(SqliteConnectionStringBuilder builder)
    {
        _connectionString = builder.ToString();
        var keeper = new SqliteConnection(_connectionString);
        keeper.Open();
        MemoryKeepers.Add(keeper);
        CreateSchema();
    }

    /// <summary>
    /// A history in memory, for tests that need a <see cref="Tracking.GameSession"/> but no file: no disk, so no file
    /// locks or "disk I/O error" from a scanner on the temp folder. It lives as long as the test process.
    /// </summary>
    internal static HistoryStore InMemory() => new(new SqliteConnectionStringBuilder
    {
        DataSource = "hp-test-" + Guid.NewGuid().ToString("N"),
        Mode = SqliteOpenMode.Memory,
        Cache = SqliteCacheMode.Shared,
    });

    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    private void CreateSchema()
    {
        using var connection = Open();
        // One commit for all schema changes on first launch or upgrade. A current history stays read-only.
        using var transaction = connection.BeginTransaction(deferred: true);
        Execute(connection, """
            CREATE TABLE IF NOT EXISTS games (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                game_key TEXT NOT NULL UNIQUE,
                started_at TEXT NOT NULL,
                ended_at TEXT NOT NULL,
                mode TEXT NOT NULL,
                game_type TEXT NOT NULL,
                format TEXT NOT NULL,
                player_name TEXT NOT NULL,
                opponent_name TEXT NOT NULL,
                hero TEXT NOT NULL,
                opponent_hero TEXT NOT NULL,
                player_class TEXT NOT NULL,
                opponent_class TEXT NOT NULL,
                result TEXT NOT NULL,
                placement INTEGER NOT NULL,
                rating_before INTEGER NULL,
                rating_after INTEGER NULL,
                turns INTEGER NOT NULL,
                deck_name TEXT NULL,
                deck_code TEXT NULL,
                tavern_tier INTEGER NOT NULL,
                final_board TEXT NULL,
                races TEXT NULL,
                rank TEXT NULL,
                source TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_games_started ON games(started_at);
            CREATE INDEX IF NOT EXISTS ix_games_mode ON games(mode);
            CREATE INDEX IF NOT EXISTS ix_games_rating ON games(mode, started_at DESC) WHERE rating_after IS NOT NULL;
            """);
        AddMissingColumns(connection);
        CreateFamilyTables(connection, transaction);
        CreateSavedDeckTables(connection);
        CreateArenaRewardTables(connection);
        CreateBookmarkTables(connection);
        transaction.Commit();
    }

    /// <summary>Columns added after the first schema, with their SQL type. Older databases get them on open.</summary>
    private static readonly (string Name, string Type)[] AddedColumns =
    [
        ("combat_results", "TEXT NULL"),
        ("offered_heroes", "TEXT NULL"),
        ("anomaly", "TEXT NULL"),
        ("rank_star_level", "INTEGER NULL"),
        ("rank_legend", "INTEGER NULL"),
        ("went_first", "INTEGER NULL"),
        ("deck_id", "INTEGER NULL"),
        ("mulligan", "TEXT NULL"),
        ("cards_drawn", "TEXT NULL"),
        ("cards_played", "TEXT NULL"),
        ("opponent_cards", "TEXT NULL"),
        ("opponent_archetype", "TEXT NULL"),
        ("replay", "TEXT NULL"),
        ("combat_odds", "TEXT NULL"),
        ("scenario_id", "INTEGER NULL"),
        ("deck_archetype", "TEXT NULL"),
        ("build", "INTEGER NULL"),
    ];

    /// <summary>The deck page's per-game card columns: large JSON, read only for the games of an open deck (<see cref="WithCards"/>).</summary>
    private static readonly HashSet<string> CardColumns = ["mulligan", "cards_drawn", "cards_played", "opponent_cards", "opponent_archetype"];

    private static readonly string[] FirstColumns =
    [
        "id", "game_key", "started_at", "ended_at", "mode", "game_type", "format", "player_name", "opponent_name", "hero", "opponent_hero",
        "player_class", "opponent_class", "result", "placement", "rating_before", "rating_after", "turns", "deck_name", "deck_code",
        "tavern_tier", "final_board", "races", "rank", "source",
    ];

    /// <summary>Every column but the card columns (read back as NULL): what lists, stats and the overlay need.</summary>
    private static readonly string ListSelect = "SELECT "
        + string.Join(", ", FirstColumns.Concat(AddedColumns.Select(c => c.Name)).Select(c => CardColumns.Contains(c) ? $"NULL AS {c}" : c))
        + " FROM games";

    /// <summary>
    /// The list columns plus <c>mulligan</c>, <c>opponent_cards</c> and <c>opponent_archetype</c> (the draws and plays
    /// stay NULL): what the profile upload sends.
    /// </summary>
    private static readonly string UploadSelect = "SELECT "
        + string.Join(", ", FirstColumns.Concat(AddedColumns.Select(c => c.Name))
            .Select(c => c is "cards_drawn" or "cards_played" ? $"NULL AS {c}" : c))
        + " FROM games";

    /// <summary>
    /// Up to <paramref name="limit"/> games saved after row <paramref name="afterId"/>, in row order, with the columns the
    /// profile upload needs: a cursor over the whole history that never holds it all in memory.
    /// </summary>
    public IReadOnlyList<GameRecord> PageForUpload(long afterId, int limit) =>
        // Games brought over from another tracker stay on this PC (docs/migration.md).
        Query($"{UploadSelect} WHERE id > $after AND source NOT IN ('{Migration.HdtImport.Source}', '{Migration.FirestoneImport.Source}') ORDER BY id;",
            p => p.AddWithValue("$after", afterId), limit);

    /// <summary>
    /// The same games read again with their card columns (mulligan, cards drawn and played, opponent cards and
    /// archetype), in the order given. Rows excluded by the optional filter are returned unchanged.
    /// </summary>
    public IReadOnlyList<GameRecord> WithCards(IReadOnlyList<GameRecord> games, Func<GameRecord, bool>? include = null)
    {
        var selected = include is null ? games : games.Where(include).ToList();
        if (selected.Count == 0)
        {
            return games;
        }

        var full = Query("SELECT * FROM games WHERE game_key IN (SELECT value FROM json_each($keys));",
                p => p.AddWithValue("$keys", System.Text.Json.JsonSerializer.Serialize(selected.Select(g => g.Key))))
            .ToDictionary(g => g.Key, StringComparer.Ordinal);
        return games.Select(g => full.GetValueOrDefault(g.Key) ?? g).ToList();
    }

    /// <summary>One game with every column, or null when no game has the key.</summary>
    public GameRecord? Game(string key) =>
        Query("SELECT * FROM games WHERE game_key = $key;", p => p.AddWithValue("$key", key)).FirstOrDefault();

    private static void AddMissingColumns(SqliteConnection connection)
    {
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var command = connection.CreateCommand())
        {
            command.CommandText = "PRAGMA table_info(games);";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                existing.Add(reader.GetString(1));
            }
        }

        foreach (var (name, type) in AddedColumns)
        {
            if (!existing.Contains(name))
            {
                Execute(connection, $"ALTER TABLE games ADD COLUMN {name} {type};");
            }
        }
    }

    public event Action? Changed;

    private int _revision;
    private int _deckRevision;

    /// <summary>Changes to history and, separately, to games eligible for deck families. Reads can race a writer.</summary>
    public int Revision => Volatile.Read(ref _revision);
    public int DeckRevision => Volatile.Read(ref _deckRevision);

    private void HistoryChanged(bool decks = true)
    {
        if (decks)
        {
            Interlocked.Increment(ref _deckRevision);
        }

        Interlocked.Increment(ref _revision);
        Changed?.Invoke();
    }

    /// <summary>Counts list queries on this store in performance checks, without retaining SQL or parameters.</summary>
    internal Action<string>? ReadingGames { get; set; }

    /// <summary>Recorded games with an outcome (the dashboard's ALL TIME tile); abandoned games are not counted.</summary>
    public int GameCount() => ScalarInt("SELECT COUNT(*) FROM games WHERE result <> 'Abandoned';");

    public bool HasPlacement(string mode) =>
        ScalarInt("SELECT EXISTS(SELECT 1 FROM games WHERE mode = $mode AND placement BETWEEN 1 AND 8);",
            p => p.AddWithValue("$mode", mode)) != 0;

    private int ScalarInt(string sql, Action<SqliteParameterCollection>? bind = null)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            bind?.Invoke(command.Parameters);
            return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
    }

    /// <summary>
    /// How far a profile backfill has read (<see cref="PageForUpload"/>): the rows up to <paramref name="afterId"/> and
    /// all rows it reads, imported games left out as there.
    /// </summary>
    public (int Done, int Total) UploadProgress(long afterId)
    {
        lock (_gate)
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*), COALESCE(SUM(CASE WHEN id <= $after THEN 1 ELSE 0 END), 0) FROM games "
                + $"WHERE source NOT IN ('{Migration.HdtImport.Source}', '{Migration.FirestoneImport.Source}');";
            command.Parameters.AddWithValue("$after", afterId);
            using var reader = command.ExecuteReader();
            return reader.Read()
                ? (Convert.ToInt32(reader.GetInt64(1), CultureInfo.InvariantCulture), Convert.ToInt32(reader.GetInt64(0), CultureInfo.InvariantCulture))
                : (0, 0);
        }
    }

    public IReadOnlyList<GameRecord> Recent(int limit = 200, string? modeFilter = null, CancellationToken cancellationToken = default)
    {
        var where = modeFilter switch
        {
            null => string.Empty,
            "Battlegrounds" => "WHERE mode IN ('Battlegrounds','Duos')",
            "Constructed" => "WHERE mode NOT IN ('Battlegrounds','Duos','Mercenaries')",
            _ => "WHERE mode = $mode",
        };
        return Query($"{ListSelect} {where} ORDER BY started_at DESC, id DESC LIMIT $limit;", p =>
        {
            p.AddWithValue("$limit", limit);
            if (modeFilter is not (null or "Battlegrounds" or "Constructed"))
            {
                p.AddWithValue("$mode", modeFilter);
            }
        }, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Candidates for the home page's three most recent decks, including every older result for their versions.
    /// <see cref="Stats.DeckFamilies.IsDeckGame"/> still decides which modes and results count.
    /// </summary>
    public IReadOnlyList<GameRecord> WithDecks(CancellationToken cancellationToken = default) =>
        Query($"{ListSelect} WHERE deck_name != '' OR deck_code != '' ORDER BY started_at DESC, id DESC;",
            null, cancellationToken: cancellationToken);

    /// <summary>
    /// One statistics page, including earlier games across period boundaries. Unlike the library's broad
    /// "Constructed" and "Battlegrounds" filters, this separates formats and Solo from Duos.
    /// </summary>
    public IReadOnlyList<GameRecord> ForStats(string modeOrFormat, IReadOnlyList<GameRecord>? deckGames = null, CancellationToken cancellationToken = default)
    {
        var where = modeOrFormat switch
        {
            "FT_STANDARD" or "FT_WILD" => "mode IN ('Ranked','Casual') AND format = $scope",
            "Battlegrounds" or "Duos" or "Arena" or "Brawl" => "mode = $scope",
            _ => throw new ArgumentOutOfRangeException(nameof(modeOrFormat)),
        };
        var reuse = modeOrFormat is "FT_STANDARD" or "FT_WILD" ? deckGames : null;
        if (reuse is not null)
        {
            where += " AND coalesce(deck_name, '') = '' AND coalesce(deck_code, '') = ''";
        }

        // Pages sort by time after filtering. Read a single mode in index order, retaining the tie breaker
        // without a temporary SQLite sort of every saved board.
        var order = modeOrFormat is "FT_STANDARD" or "FT_WILD" ? "started_at DESC, id DESC" : "id DESC";
        var rows = Query($"{ListSelect} WHERE {where} ORDER BY {order};",
            p => p.AddWithValue("$scope", modeOrFormat), cancellationToken: cancellationToken);
        if (reuse is null)
        {
            return rows;
        }

        // Deck games already came from the same history revision. Keep their objects and tie order.
        cancellationToken.ThrowIfCancellationRequested();
        var known = reuse.Where(g => Stats.StatsFilter.IsConstructed(g, modeOrFormat));
        return rows.Count == 0 ? known.ToList() : known.Concat(rows).OrderByDescending(g => g.StartedAt).ThenByDescending(g => g.Id).ToList();
    }

    /// <summary>The card page needs the full plays and draws, but only in the open format.</summary>
    public IReadOnlyList<GameRecord> ConstructedWithCards(string format) =>
        Query("SELECT * FROM games WHERE mode IN ('Ranked','Casual') AND format = $format ORDER BY started_at DESC, id DESC;",
            p => p.AddWithValue("$format", format));

    /// <summary>History rows that own these starred files, including games outside the recent list.</summary>
    public IReadOnlyList<GameRecord> WithReplayFiles(IReadOnlyCollection<string> files) =>
        files.Count == 0 ? [] : Query(ListSelect + " WHERE replay IN (SELECT value FROM json_each($files)) ORDER BY id DESC;",
            p => p.AddWithValue("$files", System.Text.Json.JsonSerializer.Serialize(files)));

    internal IReadOnlyList<GameRecord> RecentBattlegrounds(DateTime since, CancellationToken cancellationToken) =>
        Query($"{ListSelect} WHERE started_at >= $since AND mode IN ('Battlegrounds','Duos') ORDER BY started_at, id;",
            p => p.AddWithValue("$since", since.ToString("O", CultureInfo.InvariantCulture)), cancellationToken: cancellationToken);

    public IReadOnlyList<GameRecord> Since(DateTime since) =>
        Query($"{ListSelect} WHERE started_at >= $since ORDER BY started_at;",
            p => p.AddWithValue("$since", since.ToString("O", CultureInfo.InvariantCulture)));

    private IReadOnlyList<GameRecord> Query(string sql, Action<SqliteParameterCollection>? bind, int maxValid = int.MaxValue, Func<SqliteDataReader, GameRecord>? read = null,
        CancellationToken cancellationToken = default, [System.Runtime.CompilerServices.CallerMemberName] string caller = "")
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadingGames?.Invoke(caller);
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            bind?.Invoke(command.Parameters);
            using var reader = command.ExecuteReader();
            var games = read is null ? new GameReader(reader) : default;
            var list = new List<GameRecord>();
            // SQLite streams in id order for a backfill. Only a short page of readable games means the end.
            while (list.Count < maxValid && reader.Read())
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    list.Add(read is null ? games.Read() : read(reader));
                }
                catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException)
                {
                    // A malformed row is not evidence that the player owns a starred file. Other rows still load.
                    Diag.Info($"history: skipped an unreadable game ({ex.GetType().Name})");
                }
            }

            return list;
        }
    }

    // Resolve names once per result set. A migrated table may have a different column order in SELECT *.
    private readonly struct GameReader(SqliteDataReader reader)
    {
        private readonly int _id = reader.GetOrdinal("id");
        private readonly int _gameKey = reader.GetOrdinal("game_key");
        private readonly int _startedAt = reader.GetOrdinal("started_at");
        private readonly int _endedAt = reader.GetOrdinal("ended_at");
        private readonly int _mode = reader.GetOrdinal("mode");
        private readonly int _gameType = reader.GetOrdinal("game_type");
        private readonly int _format = reader.GetOrdinal("format");
        private readonly int _playerName = reader.GetOrdinal("player_name");
        private readonly int _opponentName = reader.GetOrdinal("opponent_name");
        private readonly int _hero = reader.GetOrdinal("hero");
        private readonly int _opponentHero = reader.GetOrdinal("opponent_hero");
        private readonly int _playerClass = reader.GetOrdinal("player_class");
        private readonly int _opponentClass = reader.GetOrdinal("opponent_class");
        private readonly int _result = reader.GetOrdinal("result");
        private readonly int _placement = reader.GetOrdinal("placement");
        private readonly int _turns = reader.GetOrdinal("turns");
        private readonly int _tavernTier = reader.GetOrdinal("tavern_tier");
        private readonly int _source = reader.GetOrdinal("source");
        private readonly int _deckId = reader.GetOrdinal("deck_id");
        private readonly int _ratingBefore = reader.GetOrdinal("rating_before");
        private readonly int _ratingAfter = reader.GetOrdinal("rating_after");
        private readonly int _deckName = reader.GetOrdinal("deck_name");
        private readonly int _deckCode = reader.GetOrdinal("deck_code");
        private readonly int _finalBoard = reader.GetOrdinal("final_board");
        private readonly int _races = reader.GetOrdinal("races");
        private readonly int _rank = reader.GetOrdinal("rank");
        private readonly int _combatResults = reader.GetOrdinal("combat_results");
        private readonly int _combatOdds = reader.GetOrdinal("combat_odds");
        private readonly int _offeredHeroes = reader.GetOrdinal("offered_heroes");
        private readonly int _anomaly = reader.GetOrdinal("anomaly");
        private readonly int _rankStarLevel = reader.GetOrdinal("rank_star_level");
        private readonly int _rankLegend = reader.GetOrdinal("rank_legend");
        private readonly int _wentFirst = reader.GetOrdinal("went_first");
        private readonly int _scenarioId = reader.GetOrdinal("scenario_id");
        private readonly int _build = reader.GetOrdinal("build");
        private readonly int _mulligan = reader.GetOrdinal("mulligan");
        private readonly int _cardsDrawn = reader.GetOrdinal("cards_drawn");
        private readonly int _cardsPlayed = reader.GetOrdinal("cards_played");
        private readonly int _opponentCards = reader.GetOrdinal("opponent_cards");
        private readonly int _opponentArchetype = reader.GetOrdinal("opponent_archetype");
        private readonly int _deckArchetype = reader.GetOrdinal("deck_archetype");
        private readonly int _replay = reader.GetOrdinal("replay");

        // A history snapshot may keep thousands of copies of the same class, result or deck code.
        // Share only within this query. The limit also bounds the lookup for an all-unique import.
        private readonly HashSet<string> _labels = new(StringComparer.Ordinal);

        private string Label(int column)
        {
            // Request UTF-8 before taking a view of SQLite's buffer, including on UTF-16 databases.
            var statement = reader.Handle;
            _ = SQLitePCL.raw.sqlite3_column_text(statement, column);
            var bytes = SQLitePCL.raw.sqlite3_column_blob(statement, column);
            // Look up common labels without creating a string for each match. Let the provider
            // handle nulls, embedded zeros and large imports exactly as before.
            Span<char> buffer = stackalloc char[192];
            var text = bytes.IsEmpty || bytes.Length > buffer.Length || bytes.Contains((byte)0)
                ? reader.GetString(column)
                : null;
            if (text?.Length is 0 or > 1024)
            {
                return text;
            }

            ReadOnlySpan<char> label = text is null ? buffer[..Encoding.UTF8.GetChars(bytes, buffer)] : text;
            if (_labels.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(label, out var existing))
            {
                return existing;
            }

            var value = text ?? label.ToString();
            if (_labels.Count < 2048)
            {
                _labels.Add(value);
            }

            return value;
        }

        private string? OptionalLabel(int column) => reader.IsDBNull(column) ? null : Label(column);

        public GameRecord Read()
        {
            return new GameRecord
            {
                Id = reader.GetInt64(_id),
                Key = reader.GetString(_gameKey),
                StartedAt = ReadTimestamp(reader, _startedAt),
                EndedAt = ReadTimestamp(reader, _endedAt),
                Mode = Label(_mode),
                GameType = Label(_gameType),
                Format = Label(_format),
                PlayerName = reader.GetString(_playerName),
                OpponentName = reader.GetString(_opponentName),
                HeroCardId = Label(_hero),
                OpponentHeroCardId = Label(_opponentHero),
                PlayerClass = Label(_playerClass),
                OpponentClass = Label(_opponentClass),
                Result = Label(_result),
                Placement = reader.GetInt32(_placement),
                RatingBefore = NullableInt(reader, _ratingBefore),
                RatingAfter = NullableInt(reader, _ratingAfter),
                Turns = reader.GetInt32(_turns),
                DeckName = OptionalLabel(_deckName),
                DeckCode = OptionalLabel(_deckCode),
                TavernTier = reader.GetInt32(_tavernTier),
                FinalBoard = NullableString(reader, _finalBoard),
                Races = NullableString(reader, _races),
                Rank = RankInfo.Normalize(NullableString(reader, _rank)),
                Source = Label(_source),
                CombatResults = NullableString(reader, _combatResults),
                CombatOdds = NullableString(reader, _combatOdds),
                OfferedHeroes = NullableString(reader, _offeredHeroes),
                AnomalyCardId = NullableString(reader, _anomaly),
                RankStarLevel = NullableInt(reader, _rankStarLevel),
                RankLegend = NullableInt(reader, _rankLegend),
                WentFirst = NullableInt(reader, _wentFirst) is { } first ? first != 0 : null,
                ScenarioId = NullableInt(reader, _scenarioId),
                Build = NullableInt(reader, _build),
                DeckId = reader.IsDBNull(_deckId) ? null : reader.GetInt64(_deckId),
                Mulligan = NullableString(reader, _mulligan),
                CardsDrawn = NullableString(reader, _cardsDrawn),
                CardsPlayed = NullableString(reader, _cardsPlayed),
                OpponentCards = NullableString(reader, _opponentCards),
                OpponentArchetype = NullableString(reader, _opponentArchetype),
                DeckArchetype = OptionalLabel(_deckArchetype),
                Replay = NullableString(reader, _replay),
            };
        }
    }

    private static void BindCardColumns(SqliteParameterCollection p, GameRecord game)
    {
        p.AddWithValue("$mulligan", (object?)game.Mulligan ?? DBNull.Value);
        p.AddWithValue("$drawn", (object?)game.CardsDrawn ?? DBNull.Value);
        p.AddWithValue("$played", (object?)game.CardsPlayed ?? DBNull.Value);
        p.AddWithValue("$ocards", (object?)game.OpponentCards ?? DBNull.Value);
        p.AddWithValue("$oarch", (object?)game.OpponentArchetype ?? DBNull.Value);
        p.AddWithValue("$replay", (object?)game.Replay ?? DBNull.Value);
    }

    private static DateTime ReadTimestamp(SqliteDataReader reader, int column)
    {
        // Our writer uses "O". Consume the SQLite buffer before the next read, without allocating a date string.
        var bytes = SQLitePCL.raw.sqlite3_column_blob(reader.Handle, column);
        if (Utf8Parser.TryParse(bytes, out DateTime timestamp, out var consumed, 'O') && consumed == bytes.Length)
        {
            return timestamp;
        }

        // Older databases may have a different date format or text encoding.
        return DateTime.Parse(reader.GetString(column), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
    }

    private static int? NullableInt(SqliteDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetInt32(ordinal);
    }

    private static string? NullableString(SqliteDataReader reader, int ordinal)
    {
        return reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
