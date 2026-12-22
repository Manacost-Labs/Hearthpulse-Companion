using Hearthpulse.Core.Diagnostics;

namespace Hearthpulse.Tests;

public sealed class DiagFileTests : IDisposable
{
    private readonly string _folder = TestDataFolder.Scratch("hp-diag");
    private readonly Clock _clock = new();

    public DiagFileTests() => Directory.CreateDirectory(_folder);

    private string Log => Path.Combine(_folder, "app.log");

    public void Dispose() => TestDataFolder.TryDelete(_folder);

    private string[] Lines() => File.Exists(Log) ? File.ReadAllLines(Log).Select(l => l[24..]).ToArray() : [];

    [Fact]
    public void Parts_at_rest_are_written_once_in_ten_minutes()
    {
        var log = new DiagFile(Log, time: _clock);
        for (var i = 0; i < 81; i++) // 20 minutes
        {
            log.WriteState("Tracker", active: false, $"Tracker {i}");
            log.WriteState("Window", active: false, $"Window {i}");
            _clock.Advance(TimeSpan.FromSeconds(15));
        }

        // The first of each, then both parts together every ten minutes.
        Assert.Equal(["DEBUG Tracker 0", "DEBUG Window 0", "DEBUG Window 39", "DEBUG Tracker 40", "DEBUG Window 79", "DEBUG Tracker 80"], Lines());
    }

    [Fact]
    public void A_working_part_is_written_each_time_and_so_is_the_moment_it_goes_quiet()
    {
        var log = new DiagFile(Log, time: _clock);
        log.WriteState("Tracker", active: true, "Tracker 1");
        log.WriteState("Tracker", active: true, "Tracker 2");
        log.WriteState("Tracker", active: false, "Tracker 3");
        log.WriteState("Tracker", active: false, "Tracker 4");
        log.WriteState("Tracker", active: true, "Tracker 5");
        Assert.Equal(["DEBUG Tracker 1", "DEBUG Tracker 2", "DEBUG Tracker 3", "DEBUG Tracker 5"], Lines());
    }

    [Fact]
    public void An_error_has_the_last_report_of_every_part_right_before_it()
    {
        var log = new DiagFile(Log, time: _clock);
        foreach (var i in new[] { 1, 2, 3 })
        {
            log.WriteState("Window", active: false, $"Window {i}");
            _clock.Advance(TimeSpan.FromSeconds(1));
            log.WriteState("Tracker", active: false, $"Tracker {i}");
            _clock.Advance(TimeSpan.FromSeconds(15));
        }

        log.Write("ERROR", "It broke");
        log.Write("INFO", "Next");
        Assert.Equal(["DEBUG Window 1", "DEBUG Tracker 1", "DEBUG Window 3", "DEBUG Tracker 3", "ERROR It broke", "INFO Next"], Lines());
        Assert.Equal(File.ReadAllLines(Log).Order(StringComparer.Ordinal), File.ReadAllLines(Log)); // each with its own time
    }

    [Fact]
    public void The_log_and_the_one_before_it_stay_within_twice_the_limit()
    {
        var log = new DiagFile(Log, maxBytes: 2000, time: _clock);
        for (var i = 0; i < 500; i++)
        {
            log.Write("INFO", $"Line {i}");
        }

        Assert.InRange(new FileInfo(Log).Length, 1, 2100);
        Assert.InRange(new FileInfo(Path.Combine(_folder, "app.old.log")).Length, 1900, 2100);
        Assert.Equal("INFO Line 499", Lines()[^1]);
        Assert.Equal(2, Directory.GetFiles(_folder).Length);
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override DateTimeOffset GetUtcNow() => _now;

        public override long GetTimestamp() => _now.Ticks;

        public void Advance(TimeSpan by) => _now += by;
    }
}
