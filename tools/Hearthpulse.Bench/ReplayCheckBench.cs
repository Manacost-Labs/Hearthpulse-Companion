using System.Diagnostics;
using System.Globalization;
using System.IO;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Hearthstone;
using Logix.Power;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Bench;

/// <summary>Exercise the shipping recording and sharing paths against local logs. Never upload the resulting files.</summary>
internal static class ReplayCheckBench
{
    internal static int Run(Options options, string data)
    {
        if (string.IsNullOrWhiteSpace(options.Out) || Directory.Exists(options.Out) || File.Exists(options.Out)
            || !Directory.Exists(options.Logs))
        {
            Console.Error.WriteLine("Choose an existing --logs folder and a new private --out folder.");
            return 2;
        }

        var source = Path.Combine(data, "cache", "cards.ruRU.json");
        using var stream = PackedCache.Open(PackedCache.Named(source));
        var cards = CardDb.Parse("ruRU", stream);
        var recordings = Path.Combine(options.Out, "local");
        var shared = new ReplayStore(Path.Combine(options.Out, "shared")) { AutoPrune = false };
        var logs = Directory.EnumerateFiles(options.Logs, "*power*.log", new EnumerationOptions
        {
            RecurseSubdirectories = true, MatchCasing = MatchCasing.CaseInsensitive,
            AttributesToSkip = FileAttributes.ReparsePoint,
        }).Order(StringComparer.Ordinal).ToList();
        var timer = Stopwatch.StartNew();
        int loaded = 0, rejected = 0, unfinished = 0, total = 0;
        foreach (var log in logs)
        {
            var start = HearthstoneInstall.SessionStart(Path.GetDirectoryName(log)!) ?? File.GetLastWriteTime(log);
            // Logs can be copies of the same game with different settings, so never reuse a previous file.
            var store = new ReplayStore(Path.Combine(recordings, total.ToString("D4", CultureInfo.InvariantCulture))) { AutoPrune = false };
            total++;
            var games = options.Partial ? ParsePartial(log, start, cards, store) : LogBackfill.Parse(log, start, cards, replays: store);
            foreach (var game in games)
            {
                if (game.Replay is null || (game.IsAbandoned && !options.Partial))
                {
                    unfinished++;
                    continue;
                }

                var text = store.Load(game.Replay);
                var upload = text is null ? null : ReplayUpload.Prepare(text, cards);
                var header = upload is null ? null : ReplayFile.Read(upload)?.Header;
                var frames = upload is null ? 0 : game.IsBattlegrounds
                    ? BattlegroundsMatchReplay.Parse(upload)?.Frames.Count ?? 0
                    : MatchReplay.ParseSeen(upload)?.Frames.Count ?? 0;
                var number = (loaded + rejected + 1).ToString("D4", CultureInfo.InvariantCulture);
                if (upload is null || header is null || frames <= 0 || !shared.SaveAs("game-" + number + ".hpr", upload))
                {
                    rejected++;
                    Console.Error.WriteLine($"[rejected] {number} {game.Mode} frames={frames} share={upload is not null}");
                    continue;
                }

                loaded++;
                Console.WriteLine($"[ok] {number} HPR{header.Version} {game.Mode} frames={frames} events={header.Events} truncated={header.Truncated} incomplete={game.IsAbandoned}");
            }
        }

        Console.WriteLine($"[replaycheck] logs={total} shared={loaded} rejected={rejected} unfinished/skipped={unfinished} ms={timer.ElapsedMilliseconds}");
        return loaded == 0 || rejected > 0 ? 1 : 0;
    }

    // Some sanitized fixtures retain STATE=COMPLETE but omit PLAYSTATE. Keep this opt-in path out of History.
    private static List<GameRecord> ParsePartial(string log, DateTime start, CardDb cards, ReplayStore store)
    {
        var parser = new PowerParser(start);
        var tracker = new BattlegroundsTracker { Cards = cards };
        var recorder = new ReplayRecorder(() => parser.LastTimestamp) { Cards = cards };
        var games = new List<GameRecord>();
        parser.AddListener(tracker);
        parser.AddListener(recorder);
        parser.AddListener(new PartialGames(cards, tracker, recorder, store, games));
        foreach (var line in File.ReadLines(log))
        {
            recorder.Line = line;
            parser.Feed(line);
        }
        parser.AbandonCurrentGame();
        return games;
    }

    private sealed class PartialGames(CardDb cards, BattlegroundsTracker tracker, ReplayRecorder recorder, ReplayStore store, List<GameRecord> games) : IPowerListener
    {
        public void OnGameEnded(GameState game)
        {
            if (!game.IsSpectated && GameRecords.Build(game, tracker, cards, null, "benchmark", abandoned: true) is { } row)
            {
                games.Add(ReplayCapture.Attach(row, game, recorder, tracker, store));
            }
        }
    }
}
