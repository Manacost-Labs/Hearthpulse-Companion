using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Hearthpulse.Core;
using Hearthpulse.Core.Api;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.CardPool;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.GameStats;
using Hearthpulse.Core.Hearthstone;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.SourceCapture;
using Hearthpulse.Core.Tracking;
using Microsoft.Data.Sqlite;
using static Hearthpulse.Bench.Measure;

namespace Hearthpulse.Bench;

/// <summary>
/// What the app writes to disk (docs/local-data.md, "What is written and what bounds it"): the process's own write
/// counters around a scenario, plus the files of the data folder that changed. Write calls and bytes are what the
/// process asked for; what a flush to the device adds on top is not in them.
/// </summary>
internal static class DiskBench
{
    /// <summary>Every kept log as a game played live, with everything a finished game writes; nothing is sent.</summary>
    public static int Game(Options options)
    {
        // Set before anything reads it: every request fails, so queues keep what they would send.
        Environment.SetEnvironmentVariable("HEARTHPULSE_ISOLATED", "1");
        using var http = AppServices.CreateHttp("0.0", offline: true);
        var cards = CardDb.LoadAsync("ruRU", http).GetAwaiter().GetResult();
        var catalog = CardPoolCatalog.LoadAsync(new HearthpulseApi(http), http).GetAwaiter().GetResult();
        var settings = AppSettings.Load();
        settings.PoolEndpoint = "https://pool.invalid";
        foreach (var (dir, path, start) in LogReplay.Logs(options.Logs))
        {
            Forget(start);
            var data = AppData.FromAppPaths();
            var history = new HistoryStore(AppPaths.Database) { Replays = data.Replays };
            var now = start.ToUniversalTime();
            var clock = new LogClock(() => now);
            var session = new GameSession(history, new Core.Memory.HearthstoneMemory())
            {
                Clock = () => now,
                IsHearthstoneRunning = () => true,
                ReadsMemory = false,
                Cards = cards,
            };
            session.SetCardPoolCatalog(catalog);
            using var stats = new GameStatsUploader(settings, http, history, () => data.Replays, () => cards, "0.0",
                new GameStatsQueues(Path.Combine(data.Root, "game-stats")));
            session.GameFinished += stats.OnGameFinished;
            var queue = SourceCaptureQueue.OpenAsync(Path.Combine(data.Root, "source-capture", "bench"), pendingRecords: 1 << 20, timeProvider: clock)
                .GetAwaiter().GetResult();
            queue.ConfigureAsync(new string('0', 32), "https://pool.invalid", sharing: true, explicitEnable: true).GetAwaiter().GetResult();
            long records = 0;
            session.SourceCaptureRecorded += frame =>
            {
                records++;
                queue.TryAppend(frame);
            };
            session.SetSourceCaptureEnabled(true);

            Drain();
            var spool = 0L;
            var meter = Meter.Start();
            LogReplay.Run(session, t => now = t, dir, path, start, onTick: tick =>
            {
                tick();
                // The app's writer thread keeps up with the log; the replay runs a hundred times faster and waits for it.
                while (queue.Waiting > 0)
                {
                    Thread.Sleep(0);
                }
            });
            session.StopSourceCapture();
            Drain();
            foreach (var chunk in Directory.EnumerateFiles(Path.Combine(data.Root, "source-capture", "bench"), "*.jsonl", SearchOption.AllDirectories))
            {
                spool += new FileInfo(chunk).Length;
            }

            meter.Report($"game {Path.GetFileName(dir)} ({new FileInfo(path).Length / 1048576.0:N1} MB log, {records} journal records, spool {spool / 1024:N0} KB)");
            queue.DisposeAsync().AsTask().GetAwaiter().GetResult();

            void Drain()
            {
                queue.FlushAsync().GetAwaiter().GetResult();
                // History, replay and captures are saved on pool threads after the game.
                Thread.Sleep(1500);
            }
        }

        return 0;
    }

    /// <summary>At rest: the log watcher and the tracker on the installed game's logs, --rounds minutes, the game closed.</summary>
    public static void Rest(Options options)
    {
        using var http = AppServices.CreateHttp("0.0", offline: true);
        var cards = CardDb.LoadAsync("ruRU", http).GetAwaiter().GetResult();
        var install = HearthstoneInstall.FindInstallDirectory(null);
        var session = new GameSession(new HistoryStore(AppPaths.Database), new Core.Memory.HearthstoneMemory())
        {
            ReadsMemory = false,
            Cards = cards,
            IsHearthstoneRunning = () => false,
        };
        using var watcher = new Logix.Logs.LogWatcher(session, () => install);
        watcher.Start();
        // The window's own report (App.Watchdog), as the app at rest makes it.
        using var window = new Timer(_ => Diag.State("Window", active: false,
            "Window: showed 0 snapshots (BG turn ), slowest 0 ms, longest wait 0 ms, slowest UI answer 0 ms, overlay not built, RAM 270 MB, managed 82 MB"), null, 1000, 16_000);
        Thread.Sleep(20_000);
        var meter = Meter.Start();
        Thread.Sleep(TimeSpan.FromMinutes(Math.Max(1, options.Rounds)));
        meter.Report($"{Math.Max(1, options.Rounds)} min at rest");
    }

    /// <summary>
    /// The daily refresh: every cached answer made three days old, then what the app loads at start (cards, image
    /// catalogue, both metas, the card pool) from the network; then the same start with fresh copies.
    /// </summary>
    public static void Refresh()
    {
        foreach (var file in Directory.EnumerateFiles(AppPaths.Cache, "*.json", SearchOption.TopDirectoryOnly)
                     .Concat(Directory.EnumerateFiles(Path.Combine(AppPaths.Cache, "api"), "*.json")))
        {
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-9));
        }

        Load("stale copies");
        // Asked again at once: the answers are the same, only the copies' age makes the app fetch them.
        foreach (var file in Directory.EnumerateFiles(AppPaths.Cache, "*.json", SearchOption.TopDirectoryOnly)
                     .Concat(Directory.EnumerateFiles(Path.Combine(AppPaths.Cache, "api"), "*.json")))
        {
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-9));
        }

        Load("stale copies, unchanged answers");
        Load("fresh copies");

        static void Load(string what)
        {
            using var http = Http();
            var api = new HearthpulseApi(http);
            var meter = Meter.Start();
            var cards = CardDb.LoadAsync("ruRU", http).GetAwaiter().GetResult();
            var settings = AppSettings.Load();
            _ = BattlegroundsMeta.LoadAsync(new HearthpulseData(api)).GetAwaiter().GetResult();
            foreach (var format in ConstructedMeta.Formats)
            {
                _ = ConstructedMeta.LoadAsync(new HearthpulseData(api), cards, format.Key, settings.MetaRank, settings.MetaPeriod, cards.Locale).GetAwaiter().GetResult();
            }

            _ = CardPoolCatalog.LoadAsync(api, http).GetAwaiter().GetResult();
            _ = new ManacostCardImages(Path.Combine(AppPaths.Cache, "api", "manacost-card-images.json")).GetAsync(http).GetAwaiter().GetResult();
            meter.Report("start with " + what);
        }
    }

    /// <summary>The replayed game may be in the copied history already: it is written again only when it is not.</summary>
    private static void Forget(DateTime start)
    {
        _ = new HistoryStore(AppPaths.Database);
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = AppPaths.Database }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM games WHERE started_at >= $from AND started_at < $to;";
        command.Parameters.AddWithValue("$from", start.ToUniversalTime().AddDays(-1).ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$to", start.ToUniversalTime().AddDays(2).ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    /// <summary>The log's time, for a spool that writes by the clock.</summary>
    private sealed class LogClock(Func<DateTime> now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(now(), DateTimeKind.Utc));

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => now().Ticks;
    }

    /// <summary>The process's write counters and the data folder's files, from <see cref="Start"/> to <see cref="Report"/>.</summary>
    private sealed class Meter
    {
        private readonly Dictionary<string, (long Length, DateTime Written)> _files = Files();
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly (long Bytes, int Writes) _volume = Volume();
        private IoCounters _before;

        public static Meter Start()
        {
            var meter = new Meter();
            GetProcessIoCounters(Process.GetCurrentProcess().Handle, out meter._before);
            return meter;
        }

        public void Report(string what)
        {
            GetProcessIoCounters(Process.GetCurrentProcess().Handle, out var after);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"[disk] {what}: {after.WriteOperations - _before.WriteOperations} writes, {(after.WriteBytes - _before.WriteBytes) / 1024.0:N0} KB in {_clock.Elapsed.TotalSeconds:N0} s"));
            var volume = Volume();
            Console.WriteLine($"[disk]   the whole volume, every program: {volume.Writes - _volume.Writes} writes, {(volume.Bytes - _volume.Bytes) / 1048576.0:N1} MB");
            foreach (var group in Files().Where(f => !_files.TryGetValue(f.Key, out var old) || old != f.Value)
                         .GroupBy(f => Path.GetRelativePath(AppPaths.Root, Path.GetDirectoryName(f.Key)!), StringComparer.Ordinal).Order(Comparer<IGrouping<string, KeyValuePair<string, (long Length, DateTime Written)>>>.Create((a, b) => string.CompareOrdinal(a.Key, b.Key))))
            {
                var largest = string.Join(", ", group.OrderByDescending(f => f.Value.Length).Take(6)
                    .Select(f => $"{Path.GetFileName(f.Key)} {f.Value.Length / 1024.0:N0} KB"));
                Console.WriteLine($"[disk]   {group.Key}: {group.Count()} files changed, now {group.Sum(f => f.Value.Length) / 1024.0:N0} KB ({largest})");
            }

            var all = Files();
            Console.WriteLine($"[disk]   data folder {all.Sum(f => f.Value.Length) / 1048576.0:N1} MB, cache {all.Where(f => f.Key.StartsWith(AppPaths.Cache, StringComparison.OrdinalIgnoreCase)).Sum(f => f.Value.Length) / 1048576.0:N1} MB");
        }

        private static Dictionary<string, (long Length, DateTime Written)> Files() =>
            new DirectoryInfo(AppPaths.Root).EnumerateFiles("*", SearchOption.AllDirectories)
                .ToDictionary(f => f.FullName, f => (f.Length, f.LastWriteTimeUtc), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Bytes and writes the data folder's volume has taken since the system started: what flushes add shows here, and so
    /// does everything else on the PC (compare several runs).
    /// </summary>
    private static (long Bytes, int Writes) Volume()
    {
        const uint DiskPerformance = 0x70020;
        using var handle = CreateFile(@"\\.\" + Path.GetPathRoot(AppPaths.Root)!.TrimEnd('\\'), 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        var data = new byte[256];
        return DeviceIoControl(handle, DiskPerformance, IntPtr.Zero, 0, data, data.Length, out _, IntPtr.Zero)
            ? (BitConverter.ToInt64(data, 8), BitConverter.ToInt32(data, 44))
            : (0, 0);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition,
        uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle device, uint code, IntPtr input, int inputLength, byte[] output,
        int outputLength, out int returned, IntPtr overlapped);

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperations;
        public ulong WriteOperations;
        public ulong OtherOperations;
        public ulong ReadBytes;
        public ulong WriteBytes;
        public ulong OtherBytes;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);
}
