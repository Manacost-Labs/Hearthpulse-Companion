using Hearthpulse.Core.Cards;
using Hearthpulse.Core.GameStats;
using Hearthpulse.Core.Hearthstone;
using Logix.Logs;
using HearthstoneInstall = Hearthpulse.Core.Hearthstone.HearthstoneInstall;
using Logix.Power;
using Hearthpulse.Core.Stats;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Core.Data;

public sealed record BackfillResult(int Sessions, int GamesAdded);

/// <summary>Imports finished games from every Power log the client kept on disk.</summary>
public static class LogBackfill
{
    public static BackfillResult Run(string installDir, HistoryStore history, CardDb cards, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        int sessions = 0, added = 0;
        // One trim of the replays folder at the end instead of one per imported game.
        var replays = new Replay.ReplayStore(history.Replays?.Directory ?? AppPaths.Replays) { AutoPrune = false };
        foreach (var session in HearthstoneInstall.AllLogSessions(installDir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var start = HearthstoneInstall.SessionStart(session);
            if (start is null)
            {
                continue;
            }

            foreach (var file in new[] { "Power_old.log", "Power.log" })
            {
                var path = Path.Combine(session, file);
                if (!File.Exists(path))
                {
                    continue;
                }

                sessions++;
                progress?.Report($"Reading {Path.GetFileName(session)}");
                foreach (var record in Parse(path, start.Value, cards, cancellationToken, replays, history: history))
                {
                    if (history.Add(record))
                    {
                        added++;
                    }
                    else
                    {
                        // A game saved before the My Stats fields existed gets them from its log now.
                        history.FillMissingFields(record);
                    }
                }
            }
        }

        replays.Prune();
        FillDecks(installDir, history, cards);
        return new BackfillResult(sessions, added);
    }

    /// <summary>
    /// Saves the games played while the app was closed: those that started after the newest game in the history (a game
    /// deleted from it long ago stays deleted), from the session folders written to since. Returns the games added now,
    /// oldest first; nothing without a history row, since the first import (<see cref="Run"/>) reads every session.
    /// </summary>
    public static IReadOnlyList<GameRecord> ImportMissed(string installDir, HistoryStore history, CardDb cards, CancellationToken cancellationToken = default)
    {
        // Games brought over from another tracker say nothing about what this app saw.
        if (history.Recent(50).FirstOrDefault(g => !g.FromOtherTracker) is not { } newest)
        {
            return [];
        }

        var added = new List<GameRecord>();
        foreach (var session in HearthstoneInstall.AllLogSessions(installDir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (HearthstoneInstall.SessionStart(session) is not { } start)
            {
                continue;
            }

            foreach (var file in new[] { "Power_old.log", "Power.log" })
            {
                var path = Path.Combine(session, file);
                if (!File.Exists(path) || File.GetLastWriteTime(path) <= newest.EndedAt)
                {
                    continue;
                }

                // The client writes on after a game, so the log of a saved last game is newer than it at every start.
                if (!PowerLogGames.AnyAfter(path, start, newest.StartedAt))
                {
                    continue;
                }

                foreach (var record in Parse(path, start, cards, cancellationToken, history.Replays, after: newest.StartedAt, history: history))
                {
                    if (history.Add(record))
                    {
                        added.Add(record);
                    }
                }
            }
        }

        if (added.Count > 0)
        {
            Diag.Info($"Imported {added.Count} game(s) played while the app was closed");
        }

        return added;
    }

    /// <summary>
    /// Fills the deck of Constructed games saved without a code (imported games, and live games from before the
    /// Decks.log fix) from the "Finding Game With Deck" block the same log session wrote just before each game.
    /// Also runs the one-time replay repair. Returns how many decks changed.
    /// </summary>
    public static int FillDecks(string installDir, HistoryStore history, CardDb cards)
    {
        // Runs in the background at every start: a busy database or an unreadable log must only cost this pass.
        try
        {
            RepairReplays(installDir, history, cards);
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException)
        {
            Diag.Error("Repairing past replays failed", ex);
        }

        try
        {
            var entries = DecksLog.ReadAll(installDir);
            if (entries.Count == 0)
            {
                return 0;
            }

            // Every game, Battlegrounds included: a game between two Constructed ones bounds which Finding is theirs.
            var games = history.Recent(int.MaxValue);
            var fills = DeckRecords.MatchFindings(games, entries, code => DeckRecords.ClassOf(code, cards));
            var changed = fills.Count == 0 ? 0 : history.FillDecks(fills);
            if (changed > 0)
            {
                Diag.Info($"Deck filled in for {changed} past games from Decks.log");
            }

            return changed;
        }
        catch (Exception ex) when (ex is Microsoft.Data.Sqlite.SqliteException or IOException or UnauthorizedAccessException)
        {
            Diag.Error("Filling past games' decks from Decks.log failed", ex);
            return 0;
        }
    }

    /// <summary>One background pass over old games. Never add deleted games or announce repairs as new games.</summary>
    internal static void RepairReplays(string installDir, HistoryStore history, CardDb cards)
    {
        if (history.Replays is not { } store || history.ReplaysRepaired()) return;

        var games = history.Recent(int.MaxValue).Where(g => !g.FromOtherTracker && !g.IsAbandoned && g.Mode != "Mercenaries").ToList();
        var missing = games.Where(g => !store.Contains(g.Replay)).ToDictionary(g => g.Key, StringComparer.Ordinal);
        var keys = missing.Keys.ToHashSet(StringComparer.Ordinal);
        var fixes = new Dictionary<string, GameRecord>(StringComparer.Ordinal);
        foreach (var session in HearthstoneInstall.AllLogSessions(installDir))
        {
            if (keys.Count == 0) break;
            if (HearthstoneInstall.SessionStart(session) is not { } start) continue;

            foreach (var file in new[] { "Power_old.log", "Power.log" })
            {
                var path = Path.Combine(session, file);
                if (!File.Exists(path)) continue;
                var end = File.GetLastWriteTime(path);
                if (!keys.Any(k => missing[k].StartedAt >= start && missing[k].StartedAt <= end)) continue;

                foreach (var row in Parse(path, start, cards, replays: store, onlyKeys: keys, history: history))
                {
                    if (row.Replay is not null && keys.Remove(row.Key))
                    {
                        fixes.Add(row.Key, row);
                    }
                }
            }
        }

        var restored = fixes.Count;
        foreach (var game in games)
        {
            if (game.IsBattlegrounds || fixes.ContainsKey(game.Key)) continue;
            var text = store.Load(game.Replay);
            var events = text is null ? null : Replay.ReplayFile.Read(text)?.Body;
            var repaired = Replay.ReplayHeroes.Restore(game, events ?? [], cards);
            if (repaired != game) fixes.Add(game.Key, repaired);
        }

        history.ApplyReplayRepairs(fixes.Values);
        Diag.Info($"History repair: {restored} replays restored from logs, {keys.Count} unavailable, {fixes.Count - restored} hero rows corrected");
    }

    /// <summary>
    /// The finished games of one Power log, with <paramref name="after"/> only those that started after it. With
    /// <paramref name="replays"/>, each game's match replay is saved there (a replay already saved for the game is kept);
    /// the Arena games of <paramref name="history"/> give an Arena game's replay its run score.
    /// </summary>
    public static IReadOnlyList<GameRecord> Parse(string powerLogPath, DateTime sessionStart, CardDb cards, CancellationToken cancellationToken = default,
        Replay.ReplayStore? replays = null, DateTime? after = null, IReadOnlySet<string>? onlyKeys = null, HistoryStore? history = null)
    {
        var records = new List<GameRecord>();
        var parser = new PowerParser(sessionStart);
        var constructed = new ConstructedTracker();
        var battlegrounds = new BattlegroundsTracker { Cards = cards };
        var facts = new GameFactsTracker();
        var recorder = new Replay.ReplayRecorder(() => parser.LastTimestamp) { Cards = cards };
        var collector = new Collector(records, battlegrounds, cards, facts, recorder, replays, after, onlyKeys, history);
        parser.AddListener(constructed);
        parser.AddListener(battlegrounds);
        parser.AddListener(facts);
        parser.AddListener(recorder);
        parser.AddListener(collector);

        using var stream = new FileStream(powerLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        var count = 0;
        while (reader.ReadLine() is { } line)
        {
            if (++count % 50_000 == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            recorder.Line = line;
            parser.Feed(line);
        }

        parser.AbandonCurrentGame();
        return records;
    }

    private sealed class Collector(
        List<GameRecord> records,
        BattlegroundsTracker battlegrounds,
        CardDb cards,
        GameFactsTracker facts,
        Replay.ReplayRecorder recorder,
        Replay.ReplayStore? replays,
        DateTime? after, IReadOnlySet<string>? onlyKeys, HistoryStore? history) : IPowerListener
    {
        public void OnGameEnded(GameState game)
        {
            // A game watched in spectator mode is somebody else's: not imported, no replay either.
            if (game.IsSpectated || (onlyKeys is not null && !onlyKeys.Contains(GameRecords.KeyOf(game))))
            {
                return;
            }

            if (GameRecords.Build(game, battlegrounds, cards, null, "backfill", facts: facts) is { } record && (after is null || record.StartedAt > after))
            {
                // An Arena run's score: the saved Arena games and those of this log before the game.
                var arena = StatsFilter.IsArena(record) ? (history?.Recent(ArenaRunRecord.RecentGames, "Arena") ?? []).Concat(records) : null;
                records.Add(replays is null ? record : Replay.ReplayCapture.Attach(record, game, recorder, battlegrounds, replays, arenaGames: arena));
            }
        }
    }
}
