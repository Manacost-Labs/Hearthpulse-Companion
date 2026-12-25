using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Avalonia;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using static Hearthpulse.Bench.Measure;
using AvaloniaPriority = Avalonia.Threading.DispatcherPriority;
using AvaloniaUi = Avalonia.Threading.Dispatcher;

namespace Hearthpulse.Bench;

/// <summary>
/// History in the main window on the data copy's own games and replays: its cards built, the page opened for the first
/// time, a mode filter there and back, the list scrolled to its end and back by 48 px, and the memory after each. One UI
/// a process (HP_BENCH_UI=wpf, the default, or avalonia), as in <see cref="HomeBench"/>. HP_BENCH_PAGE=battlegrounds
/// measures Battlegrounds instead: Duos for the filter, the whole page scrolled. HP_BENCH_PAGE=match: a game's page
/// (<c>LibraryBench.Match.cs</c>); Standard, Wild, Arena or Brawl: that page (<c>LibraryBench.SidePage.cs</c>); Deck,
/// Wrapped, Collection or Achievements: that one (<c>LibraryBench.Shelf.cs</c>).
/// </summary>
internal static partial class LibraryBench
{
    /// <summary>A UI's window to the measuring: <c>Turn</c> runs the queue and draws a frame, <c>Rest</c> with the background work
    /// (a row draws its table there the first time), <c>Idle</c> empties the queue.</summary>
    private sealed record Page(Func<Task> Refresh, Func<Task> LibraryIdle, Func<string, Task> Filter, Action Open, Action Turn, Action Rest, Action Idle,
        Func<(double Offset, double End, int Rows)> List, Action<double> ScrollTo);

    /// <summary>A sidebar page of <c>LibraryBench.SidePage.cs</c>; null without one.</summary>
    private static string? SidePage => Environment.GetEnvironmentVariable("HP_BENCH_PAGE") is "Standard" or "Wild" or "Arena" or "Brawl" ? Environment.GetEnvironmentVariable("HP_BENCH_PAGE") : null;

    private static bool Battlegrounds => Environment.GetEnvironmentVariable("HP_BENCH_PAGE") == "battlegrounds";

    public static void Run(Options options)
    {
        using var http = Http();
        var cards = CardDb.LoadAsync("ruRU", http).GetAwaiter().GetResult();
        var history = new HistoryStore(AppPaths.Database);
        Console.WriteLine($"[library] {history.GameCount()} games");
        if (Environment.GetEnvironmentVariable("HP_BENCH_UI") == "avalonia")
        {
            Avalonia(http, cards, history, options.Rounds);
        }
        else
        {
            Wpf(http, cards, history, options.Rounds);
        }
    }

    private static void Wpf(System.Net.Http.HttpClient http, CardDb cards, HistoryStore history, int rounds)
    {
        var (app, settings) = WpfBench.NewApplication();
        App.Infrastructure.CardArt.Http = http;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var vm = new App.Main.MainViewModel(history, settings, Core.Hosting.AppData.FromAppPaths());
        var main = WpfBench.OffScreen(new App.Main.MainWindow(vm));
        main.Show();
        WpfBench.Pump();
        // The first frame makes WPF open the display device, 0.4 s in which everything that draws waits.
        WindowBench.Run(TimeSpan.FromSeconds(2));
        vm.SetCards(cards);
        if (ShelfPage is { } shelf)
        {
            WpfShelf(main, vm, shelf, rounds);
            WpfBench.Close(main, settings);
            GC.KeepAlive(app);
            return;
        }

        if (SidePage is { } side)
        {
            WpfSidePage(main, vm, side, rounds);
            WpfBench.Close(main, settings);
            GC.KeepAlive(app);
            return;
        }

        if (Battlegrounds)
        {
            ScrollViewer? page = null;
            ScrollViewer Whole() => page ??= Child<ScrollViewer>(main.PageBattlegrounds)!;
            Run(new Page(vm.RefreshAsync, () => Task.CompletedTask, f => Mode(vm, vm.SetBgMode, f), () => main.ShowPage("Battlegrounds"),
                () => WpfBench.Pump(DispatcherPriority.Input), () => WpfBench.Pump(DispatcherPriority.Background), () => WpfBench.Pump(),
                () => (Whole().VerticalOffset, Whole().ScrollableHeight, 0), y => Whole().ScrollToVerticalOffset(y)), "WPF", rounds);
            WpfBench.ImageCaches();
            WpfBench.Close(main, settings);
            GC.KeepAlive(app);
            return;
        }

        if (OneMatch)
        {
            var scroller = (ScrollViewer)main.FindName("PageMatch");
            RunMatch(new MatchSteps(vm.OpenMatchPageAsync, () => vm.MatchPage.Back.Execute(null), () => vm.MatchPage.FrameMax, f => vm.MatchPage.Frame = f), new Page(vm.RefreshAsync,
                () => Task.CompletedTask, _ => Task.CompletedTask, () => main.ShowPage("History"), () => WpfBench.Pump(DispatcherPriority.Input), () => WpfBench.Pump(DispatcherPriority.Background),
                () => WpfBench.Pump(), () => (scroller.VerticalOffset, scroller.ScrollableHeight, 0), y => scroller.ScrollToVerticalOffset(y)), history, "WPF", rounds);
            WpfBench.Close(main, settings);
            GC.KeepAlive(app);
            return;
        }

        ListBox? list = null;
        ScrollViewer? scroll = null;
        ListBox List() => list ??= Child<ListBox>(Child<App.Main.Match.ReplayLibraryView>(main.PageHistory)!, l => l.Name == "List")!;
        ScrollViewer Scroll() => scroll ??= Child<ScrollViewer>(List())!;
        Run(new Page(vm.RefreshAsync, () => LibraryIdle(vm), f => Filter(vm.SetHistoryFilter, f), () => main.ShowPage("History"),
            () => WpfBench.Pump(DispatcherPriority.Input), () => WpfBench.Pump(DispatcherPriority.Background), () => WpfBench.Pump(),
            () => (Scroll().VerticalOffset, Scroll().ScrollableHeight, Child<VirtualizingStackPanel>(List())!.Children.Count),
            y => Scroll().ScrollToVerticalOffset(y)), "WPF", rounds);
        WpfBench.ImageCaches();
        WpfBench.Close(main, settings);
        GC.KeepAlive(app);
    }

    private static T? Child<T>(System.Windows.DependencyObject root, Func<T, bool>? fits = null) where T : System.Windows.DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var next = VisualTreeHelper.GetChild(root, i);
            if (next is T found && fits?.Invoke(found) != false)
            {
                return found;
            }

            if (Child(next, fits) is { } inside)
            {
                return inside;
            }
        }

        return null;
    }

    private static void Avalonia(System.Net.Http.HttpClient http, CardDb cards, HistoryStore history, int rounds)
    {
        AppBuilder.Configure<UI.HearthpulseApp>().UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).WithInterFont().SetupWithoutStarting();
        var settings = AppSettings.Load();
        Core.Localization.Loc.Instance.SetLanguage(settings.InterfaceLanguage());
        UI.Infrastructure.CardArt.Http = http;
        SynchronizationContext.SetSynchronizationContext(new global::Avalonia.Threading.AvaloniaSynchronizationContext(AvaloniaUi.UIThread, AvaloniaPriority.Default));
        var vm = new UI.Main.MainViewModel(history, settings, Core.Hosting.AppData.FromAppPaths());
        var view = new UI.Main.MainView { DataContext = vm };
        var window = new global::Avalonia.Controls.Window { Width = 1400, Height = 900, Content = view };
        window.Show();
        Frame(AvaloniaPriority.SystemIdle);
        vm.SetCards(cards);
        if (ShelfPage is { } shelf)
        {
            AvaloniaShelf(view, vm, shelf, rounds);
            window.Close();
            return;
        }

        if (SidePage is { } side)
        {
            AvaloniaSidePage(view, vm, side, rounds);
            window.Close();
            return;
        }

        if (Battlegrounds)
        {
            global::Avalonia.Controls.ScrollViewer? page = null;
            global::Avalonia.Controls.ScrollViewer Whole() => page ??= view.GetVisualDescendants().OfType<UI.Main.Pages.BattlegroundsPage>().First()
                .GetVisualDescendants().OfType<global::Avalonia.Controls.ScrollViewer>().First();
            Run(new Page(vm.RefreshAsync, () => Task.CompletedTask, f => Mode(vm, vm.SetBgMode, f), () => view.ShowPage("Battlegrounds"),
                () => Frame(AvaloniaPriority.Input), () => Frame(AvaloniaPriority.Background), () => Frame(AvaloniaPriority.SystemIdle),
                () => (Whole().Offset.Y, Whole().Extent.Height - Whole().Viewport.Height, 0), y => Whole().Offset = new global::Avalonia.Vector(0, y)), "Avalonia", rounds);
            window.Close();
            return;
        }

        if (OneMatch)
        {
            global::Avalonia.Controls.ScrollViewer? match = null;
            global::Avalonia.Controls.ScrollViewer Whole() => match ??= view.GetVisualDescendants().OfType<global::Avalonia.Controls.ScrollViewer>().First(s => s.Name == "PageMatch");
            RunMatch(new MatchSteps(vm.OpenMatchPageAsync, () => vm.MatchPage.Back.Execute(null), () => vm.MatchPage.FrameMax, f => vm.MatchPage.Frame = f), new Page(vm.RefreshAsync,
                () => Task.CompletedTask, _ => Task.CompletedTask, () => view.ShowPage("History"), () => Frame(AvaloniaPriority.Input), () => Frame(AvaloniaPriority.Background),
                () => Frame(AvaloniaPriority.SystemIdle), () => (Whole().Offset.Y, Whole().Extent.Height - Whole().Viewport.Height, 0),
                y => Whole().Offset = new global::Avalonia.Vector(0, y)), history, "Avalonia", rounds);
            window.Close();
            return;
        }

        global::Avalonia.Controls.ListBox? list = null;
        global::Avalonia.Controls.ListBox List() => list ??= view.GetVisualDescendants().OfType<UI.Main.Match.ReplayLibraryView>().First()
            .GetVisualDescendants().OfType<global::Avalonia.Controls.ListBox>().First(l => l.Name == "List");
        global::Avalonia.Controls.ScrollViewer? scroll = null;
        global::Avalonia.Controls.ScrollViewer Scroll() => scroll ??= List().GetVisualDescendants().OfType<global::Avalonia.Controls.ScrollViewer>().First();
        Run(new Page(vm.RefreshAsync, () => LibraryIdle(vm), f => Filter(vm.SetHistoryFilter, f), () => view.ShowPage("History"),
            () => Frame(AvaloniaPriority.Input), () => Frame(AvaloniaPriority.Background), () => Frame(AvaloniaPriority.SystemIdle),
            () => (Scroll().Offset.Y, Scroll().Extent.Height - Scroll().Viewport.Height, List().GetVisualDescendants().OfType<global::Avalonia.Controls.VirtualizingStackPanel>().First().Children.Count),
            y => Scroll().Offset = new global::Avalonia.Vector(0, y)), "Avalonia", rounds);
        window.Close();
    }

    /// <summary>Runs the queue down to <paramref name="until"/> and draws a frame, as the compositor would.</summary>
    private static void Frame(AvaloniaPriority until)
    {
        AvaloniaUi.UIThread.RunJobs(until);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        AvaloniaUi.UIThread.RunJobs(until);
    }

    private static Task Filter(System.Windows.Input.ICommand command, string filter)
    {
        command.Execute(filter);
        return Task.CompletedTask;
    }

    /// <summary>Solo or Duos, done when their stats, built on a pool thread, are in.</summary>
    private static Task Mode(System.ComponentModel.INotifyPropertyChanged vm, System.Windows.Input.ICommand command, string filter)
    {
        var arrived = new TaskCompletionSource();
        void OnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "BgPlaces")
            {
                vm.PropertyChanged -= OnChanged;
                arrived.TrySetResult();
            }
        }

        vm.PropertyChanged += OnChanged;
        command.Execute(filter == "All" ? "Battlegrounds" : "Duos");
        return arrived.Task;
    }

    private static Task LibraryIdle(object vm) =>
        (Task)vm.GetType().GetMethod("LibraryIdleAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(vm, null)!;

    private static void Run(Page page, string ui, int rounds)
    {
        Step("cards built", () => Wait(page.Refresh()));
        Memory("cards built");
        Step("page opened", page.Open);
        Settle();
        Memory("page opened, its art in");
        Step("filter there", () => Wait(page.Filter("Battlegrounds")));
        Step("filter back", () => Wait(page.Filter("All")));
        // Warm-up: the rows of one way down, so that their art and code are in.
        Scroll(print: false);
        Settle();
        for (var round = 1; round <= rounds; round++)
        {
            Scroll(print: true, round);
        }

        Settle();
        Memory("scrolled there and back");

        void Step(string what, Action action)
        {
            var allocated = GC.GetTotalAllocatedBytes();
            var clock = Stopwatch.StartNew();
            action();
            page.Turn();
            var drawn = clock.Elapsed.TotalMilliseconds;
            Wait(page.LibraryIdle());
            page.Turn();
            var filled = clock.Elapsed.TotalMilliseconds;
            page.Idle();
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"[library] {ui} {what,-22} drawn {drawn,6:N0} ms, filled {filled,6:N0} ms, idle {clock.Elapsed.TotalMilliseconds,6:N0} ms, alloc {Mb(GC.GetTotalAllocatedBytes() - allocated)}"));
        }

        void Wait(Task task)
        {
            while (!task.IsCompleted)
            {
                page.Turn();
            }

            task.GetAwaiter().GetResult();
        }

        void Settle()
        {
            for (var clock = Stopwatch.StartNew(); clock.ElapsedMilliseconds < 3000; Thread.Sleep(5))
            {
                page.Rest();
            }
        }

        void Scroll(bool print, int round = 0)
        {
            var steps = new List<double>();
            var peak = 0;
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            foreach (var direction in new[] { 1, -1 })
            {
                while (page.List() is var (offset, end, rows) && (direction > 0 ? offset < end - 0.5 : offset > 0.5))
                {
                    if (steps.Count > 5000)
                    {
                        throw new InvalidOperationException("Scrolling stalled");
                    }

                    peak = Math.Max(peak, rows);
                    var start = Stopwatch.GetTimestamp();
                    page.ScrollTo(Math.Clamp(offset + (direction * 48), 0, end));
                    page.Rest();
                    steps.Add(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
                }
            }

            if (print)
            {
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"[library] {ui} scroll #{round} {steps.Count} steps, {Spread(steps)}, >16.7ms {steps.Count(v => v > 16.7)}, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / steps.Count} B/step, peak rows {peak}"));
            }
        }
    }
}
