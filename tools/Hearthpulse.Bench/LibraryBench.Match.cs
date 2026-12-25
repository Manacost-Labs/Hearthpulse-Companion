using System.Diagnostics;
using System.Globalization;
using Hearthpulse.Core.Data;
using static Hearthpulse.Bench.Measure;

namespace Hearthpulse.Bench;

/// <summary>
/// HP_BENCH_PAGE=match: the page of the newest Battlegrounds and the newest Constructed game with a replay: opened twice,
/// its steps one by one (up to 200, spread over the game), then scrolled to its end and back.
/// </summary>
internal static partial class LibraryBench
{
    private sealed record MatchSteps(Func<string, Task<bool>> Open, Action Back, Func<int> Last, Action<int> GoTo);

    private static bool OneMatch => Environment.GetEnvironmentVariable("HP_BENCH_PAGE") == "match";

    private static void RunMatch(MatchSteps match, Page page, HistoryStore history, string ui, int rounds)
    {
        Wait(page.Refresh());
        page.Open();
        Rest(3000);
        Memory("History open");
        var games = history.Recent(400).Where(g => g.Replay is not null).ToList();
        foreach (var game in new[] { games.FirstOrDefault(g => g.IsBattlegrounds), games.FirstOrDefault(g => !g.IsBattlegrounds) })
        {
            if (game is null)
            {
                Console.WriteLine("[library] no such game with a replay");
                continue;
            }

            for (var round = 1; round <= 2; round++)
            {
                var allocated = GC.GetTotalAllocatedBytes();
                var clock = Stopwatch.StartNew();
                Wait(match.Open(game.Key));
                page.Turn();
                var drawn = clock.Elapsed.TotalMilliseconds;
                page.Idle();
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"[library] {ui} {game.Mode + " open " + round,-22} drawn {drawn,6:N0} ms, filled {drawn,6:N0} ms, idle {clock.Elapsed.TotalMilliseconds,6:N0} ms, alloc {Mb(GC.GetTotalAllocatedBytes() - allocated)}"));
                Rest(3000);
                if (round == 1)
                {
                    match.Back();
                    Rest(1000);
                }
            }

            // Once through first, so that the art and the compiled code are in.
            var every = Math.Max(1, match.Last() / 200);
            Steps();
            Rest(1000);
            Spreads("steps", Steps());
            match.GoTo(match.Last() / 2);
            Rest(1000);
            Scroll();
            for (var round = 1; round <= rounds; round++)
            {
                Spreads("scroll #" + round.ToString(CultureInfo.InvariantCulture), Scroll());
            }

            Memory(game.Mode + " page used");
            match.Back();
            Rest(1000);

            List<double> Steps()
            {
                var times = new List<double>();
                for (var step = 0; step <= match.Last(); step += every)
                {
                    var start = Stopwatch.GetTimestamp();
                    match.GoTo(step);
                    page.Rest();
                    times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                }

                return times;
            }

            void Spreads(string what, List<double> times) =>
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[library] {ui} {game.Mode} {what} {times.Count} steps, {Spread(times)}, >16.7ms {times.Count(v => v > 16.7)}"));
        }

        List<double> Scroll()
        {
            var times = new List<double>();
            foreach (var direction in new[] { 1, -1 })
            {
                while (times.Count < 5000 && page.List() is var (offset, end, _) && (direction > 0 ? offset < end - 0.5 : offset > 0.5))
                {
                    var start = Stopwatch.GetTimestamp();
                    page.ScrollTo(Math.Clamp(offset + (direction * 48), 0, end));
                    page.Rest();
                    times.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                }
            }

            return times;
        }

        void Wait(Task task)
        {
            while (!task.IsCompleted)
            {
                page.Turn();
            }

            task.GetAwaiter().GetResult();
        }

        void Rest(int milliseconds)
        {
            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < milliseconds; Thread.Sleep(5))
            {
                page.Rest();
            }
        }
    }
}
