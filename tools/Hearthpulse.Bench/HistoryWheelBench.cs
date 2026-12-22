using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Avalonia;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Share;
using Hearthpulse.Core.Stats;
using A = Hearthpulse.UI.Main.Match;
using W = Hearthpulse.App.Main.Match;

namespace Hearthpulse.Bench;

/// <summary>History's own scrolling ListBox, row template and board. Warm art isolates scrolling from the network.</summary>
internal static class HistoryWheelBench
{
    private static readonly IReadOnlyList<BgBoardMinion> Board = BattlegroundsStats.FinalBoard(BoardShareScene.Game(false, 7));

    public static void Run(Options options)
    {
        var count = options.Games > 0 ? options.Games : 300;
        var ui = Environment.GetEnvironmentVariable("HP_BENCH_UI") ?? "both";
        if (ui is "both" or "wpf")
        {
            Wpf(count, options.Rounds);
        }

        if (ui is "both" or "ava")
        {
            var thread = new Thread(() => Ava(count, options.Rounds));
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
        }
    }

    private static MinionFace Face(BgBoardMinion member, int row) =>
        new(member.CardId, member.Attack + row, member.Health + row, member.Golden) { Marks = member.Marks };

    private static void Wpf(int count, int rounds)
    {
        var (app, _) = WpfBench.NewApplication();
        var ready = Board.Count(m => Hearthpulse.App.Infrastructure.CardArt.GetAsync(ArtKind.Portrait, m.CardId).GetAwaiter().GetResult() is not null);
        var view = new W.ReplayLibraryView();
        var list = (ListBox)view.FindName("List");
        var summary = typeof(W.LibraryCard).GetProperty(nameof(W.LibraryCard.Summary))!;
        list.ItemsSource = Enumerable.Range(0, count).Select(i =>
        {
            var row = new W.LibraryCard(ReplayShelf.Recent, null, null, true) { Title = $"Game {i}", Caption = "Tier 6" };
            summary.SetValue(row, W.LibrarySummary.Of([], Board.Select(m =>
            {
                var face = Face(m, i);
                return new W.LibraryMinion(m.CardId, "", m.Golden, face.Has(FaceMarks.Taunt), face.Has(FaceMarks.DivineShield),
                    m.CardId, face.Attack, face.Health) { Face = face };
            }).ToList()));
            return row;
        }).ToList();
        var window = new Window
        {
            Width = 930, Height = 580, Left = -22000, Top = -20000, WindowStartupLocation = WindowStartupLocation.Manual,
            WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false, Content = view,
        };
        window.Show();
        WpfBench.Pump();
        var scroll = Child<ScrollViewer>(list)!;
        var panel = Child<VirtualizingStackPanel>(list)!;
        MeasureScroll("WPF", count, rounds, ready, () => scroll.VerticalOffset, () => scroll.ScrollableHeight,
            () => panel.Children.Count, y =>
            {
                scroll.ScrollToVerticalOffset(y);
                WpfBench.Pump(DispatcherPriority.Input);
            });
        window.Close();
        GC.KeepAlive(app);
    }

    private static T? Child<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var next = VisualTreeHelper.GetChild(root, i);
            if ((next as T ?? Child<T>(next)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static void Ava(int count, int rounds)
    {
        AppBuilder.Configure<Hearthpulse.UI.HearthpulseApp>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont().SetupWithoutStarting();
        var ready = Board.Count(m => Hearthpulse.UI.Infrastructure.CardArt.GetAsync(ArtKind.Portrait, m.CardId).GetAwaiter().GetResult() is not null);
        var view = new A.ReplayLibraryView();
        var list = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.ListBox>(view, "List")!;
        var summary = typeof(A.LibraryCard).GetProperty(nameof(A.LibraryCard.Summary))!;
        list.ItemsSource = Enumerable.Range(0, count).Select(i =>
        {
            var row = new A.LibraryCard(ReplayShelf.Recent, null, null, true) { Title = $"Game {i}", Caption = "Tier 6" };
            summary.SetValue(row, A.LibrarySummary.Of([], Board.Select(m =>
            {
                var face = Face(m, i);
                return new A.LibraryMinion(m.CardId, "", m.Golden, face.Has(FaceMarks.Taunt), face.Has(FaceMarks.DivineShield),
                    m.CardId, face.Attack, face.Health) { Face = face };
            }).ToList()));
            return row;
        }).ToList();
        var window = new Avalonia.Controls.Window { Width = 930, Height = 580, Content = view };
        window.Show();
        static void Frame()
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        Frame();
        var scroll = list.GetVisualDescendants().OfType<Avalonia.Controls.ScrollViewer>().First();
        var panel = list.GetVisualDescendants().OfType<Avalonia.Controls.VirtualizingStackPanel>().First();
        MeasureScroll("Avalonia", count, rounds, ready, () => scroll.Offset.Y, () => scroll.Extent.Height - scroll.Viewport.Height,
            () => panel.Children.Count, y =>
            {
                scroll.Offset = new Avalonia.Vector(0, y);
                Frame();
            });
        window.Close();
    }

    private static void MeasureScroll(string ui, int games, int rounds, int ready, Func<double> offset, Func<double> end,
        Func<int> containers, Action<double> scroll)
    {
        if (end() <= 0)
        {
            throw new InvalidOperationException("The board list did not fill its viewport");
        }

        Console.WriteLine($"[historywheel] {ui} {games} rows, {ready}/7 portraits cached, {containers()} initial containers, range {end():F0}");
        for (var i = 0; i < 32; i++)
        {
            scroll(offset() + 48);
        }

        scroll(0);
        for (var round = 1; round <= rounds; round++)
        {
            var steps = new List<double>(games * 8);
            var peak = 0;
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            foreach (var direction in new[] { 1, -1 })
            {
                while (direction > 0 ? offset() < end() - 0.5 : offset() > 0.5)
                {
                    if (steps.Count > games * 16)
                    {
                        throw new InvalidOperationException("Scrolling stalled");
                    }

                    var next = Math.Clamp(offset() + (direction * 48), 0, end());
                    var start = Stopwatch.GetTimestamp();
                    scroll(next);
                    steps.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                    peak = Math.Max(peak, containers());
                }
            }

            var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
            Console.WriteLine(FormattableString.Invariant(
                $"[historywheel] {ui} #{round} {steps.Count} steps, {Measure.Spread(steps)}, >16.7ms {steps.Count(v => v > 16.7)}, {allocated / steps.Count} B/step, peak containers {peak}"));
        }
    }
}
