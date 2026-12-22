using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using Avalonia;
using Avalonia.Headless;
using Hearthpulse.Core;
using Hearthpulse.Core.Api;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using static Hearthpulse.Bench.Measure;
using AvaloniaPriority = Avalonia.Threading.DispatcherPriority;
using AvaloniaUi = Avalonia.Threading.Dispatcher;

namespace Hearthpulse.Bench;

/// <summary>
/// The main window's first minute on Home: shown empty, filled with the history, then Battlegrounds opened. One UI a process
/// (HP_BENCH_UI=wpf, the default, or avalonia), because the second one would find the card data and the pages' code warm. The
/// history is the one of <c>ram</c>. Battlegrounds is opened once My stats are built (they come from a background thread, and a
/// page without them costs a sixth of the full one), or at once with HP_BENCH_OPEN=now, where only the total is comparable.
/// </summary>
internal static class HomeBench
{
    public static void Run(Options options)
    {
        var avalonia = Environment.GetEnvironmentVariable("HP_BENCH_UI") == "avalonia";
        using var http = Http();
        var cards = CardDb.LoadAsync("ruRU", http).GetAwaiter().GetResult();
        var n = options.Games > 0 ? options.Games : 3000;
        var history = new HistoryStore(Path.Combine(Path.GetTempPath(), $"hp-bench-ram-{n}.db"));
        if (history.GameCount() < n)
        {
            CoreBench.Fill(history, CoreBench.SeedGames(options.Logs, cards), n);
        }

        if (avalonia)
        {
            Avalonia(http, cards, history);
        }
        else
        {
            Wpf(http, cards, history);
        }
    }

    private static (BattlegroundsMeta? Battlegrounds, ConstructedMeta? Constructed) Metas(System.Net.Http.HttpClient http, CardDb cards, AppSettings settings)
    {
        var api = new HearthpulseApi(http);
        return (BattlegroundsMeta.LoadAsync(new HearthpulseData(api)).GetAwaiter().GetResult(),
            ConstructedMeta.LoadAsync(new HearthpulseData(api), cards, settings.MetaFormat, settings.MetaRank, settings.MetaPeriod, cards.Locale).GetAwaiter().GetResult());
    }

    private static void Wpf(System.Net.Http.HttpClient http, CardDb cards, HistoryStore history)
    {
        var (app, settings) = WpfBench.NewApplication();
        App.Infrastructure.CardArt.Http = http;
        // Every fade makes WPF wait for its render thread when it starts and ends; HP_BENCH_MOTION=0 leaves the page's own cost.
        App.Infrastructure.Motion.Reduced = Environment.GetEnvironmentVariable("HP_BENCH_MOTION") == "0";
        var metas = Metas(http, cards, settings);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var vm = new App.Main.MainViewModel(history, settings, Core.Hosting.AppData.FromAppPaths());
        var main = WpfBench.OffScreen(new App.Main.MainWindow(vm));
        main.Show();
        if (Environment.GetEnvironmentVariable("HP_BENCH_ONSCREEN") == "1")
        {
            // On the primary screen, so Windows composes it, nearly invisible and click-through (WS_EX_LAYERED | WS_EX_TRANSPARENT).
            var handle = new System.Windows.Interop.WindowInteropHelper(main).Handle;
            SetWindowLongPtr(handle, -20, GetWindowLongPtr(handle, -20) | 0x80000 | 0x20 | 0x08000000);
            SetLayeredWindowAttributes(handle, 0, 5, 2);
            main.Left = main.Top = 0;
        }

        WpfBench.Pump();
        Memory("window shown");
        // The first frame makes WPF open the display device, 0.4 s in which everything that draws waits.
        WindowBench.Run(TimeSpan.FromSeconds(2));

        var last = Stopwatch.GetTimestamp();
        var worst = TimeSpan.Zero;
        var input = new DispatcherTimer(TimeSpan.FromMilliseconds(10), DispatcherPriority.Input, (_, _) =>
        {
            var gap = Stopwatch.GetElapsedTime(last);
            worst = gap > worst ? gap : worst;
            last = Stopwatch.GetTimestamp();
        }, Dispatcher.CurrentDispatcher);
        input.Start();
        Run(Load, () => WpfBench.Pump(DispatcherPriority.Background), () => WpfBench.Pump(DispatcherPriority.Input), () => WpfBench.Pump(), () => main.ShowPage("Battlegrounds"), vm, nameof(vm.HistoryCount), nameof(vm.BgStatTiles), () => worst);
        input.Stop();
        Memory("Battlegrounds opened");
        WpfBench.Close(main, settings);
        GC.KeepAlive(app);

        Task Load()
        {
            vm.SetCards(cards);
            vm.SetMeta(metas.Battlegrounds);
            vm.SetConstructedMeta(metas.Constructed);
            return vm.RefreshAsync();
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(nint window, int index);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern nint SetWindowLongPtr(nint window, int index, nint value);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);

    private static void Avalonia(System.Net.Http.HttpClient http, CardDb cards, HistoryStore history)
    {
        AppBuilder.Configure<UI.HearthpulseApp>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .SetupWithoutStarting();
        var settings = AppSettings.Load();
        Core.Localization.Loc.Instance.SetLanguage(settings.InterfaceLanguage());
        UI.Infrastructure.CardArt.Http = http;
        UI.Infrastructure.Motion.Reduced = Environment.GetEnvironmentVariable("HP_BENCH_MOTION") == "0";
        var metas = Metas(http, cards, settings);
        SynchronizationContext.SetSynchronizationContext(new global::Avalonia.Threading.AvaloniaSynchronizationContext(AvaloniaUi.UIThread, AvaloniaPriority.Default));
        var vm = new UI.Main.MainViewModel(history, settings, Core.Hosting.AppData.FromAppPaths());
        var view = new UI.Main.MainView { DataContext = vm };
        var window = new global::Avalonia.Controls.Window { Width = 1400, Height = 900, Content = view };
        window.Show();
        Frame(AvaloniaPriority.SystemIdle);
        Memory("window shown");

        Run(Load, () => Frame(AvaloniaPriority.Background), () => Frame(AvaloniaPriority.Input), () => Frame(AvaloniaPriority.SystemIdle), () => view.ShowPage("Battlegrounds"), vm, nameof(vm.HistoryCount), nameof(vm.BgStatTiles), null);
        Memory("Battlegrounds opened");
        window.Close();

        Task Load()
        {
            vm.SetCards(cards);
            vm.SetMeta(metas.Battlegrounds);
            vm.SetConstructedMeta(metas.Constructed);
            return vm.RefreshAsync();
        }
    }

    /// <summary>Runs the queue down to <paramref name="until"/> and draws a frame, as the compositor would.</summary>
    private static void Frame(AvaloniaPriority until)
    {
        AvaloniaUi.UIThread.RunJobs(until);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        AvaloniaUi.UIThread.RunJobs(until);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run(Func<Task> refresh, Action turn, Action ready, Action idle, Action open, System.ComponentModel.INotifyPropertyChanged vm,
        string historyArrived, string statsArrived, Func<TimeSpan>? worst)
    {
        var clock = Stopwatch.StartNew();
        double? read = null;
        double? stats = null;
        double? shown = null;
        vm.PropertyChanged += (_, e) =>
        {
            read ??= e.PropertyName == historyArrived ? clock.Elapsed.TotalMilliseconds : null;
            // The card data alone already builds them once, with no games.
            stats ??= read is not null && e.PropertyName == statsArrived ? clock.Elapsed.TotalMilliseconds : null;
        };
        var allocated = GC.GetTotalAllocatedBytes();
        var paused = GC.GetTotalPauseDuration();
        var task = refresh();
        while (!task.IsCompleted)
        {
            if (shown is not null)
            {
                turn();
                continue;
            }

            var arrivedBefore = read is not null;
            ready();
            shown = arrivedBefore ? clock.Elapsed.TotalMilliseconds : null;
        }

        ready();
        shown ??= clock.Elapsed.TotalMilliseconds;
        idle();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[home] fill: history read {read,5:N0} ms, rows shown {shown,5:N0} ms, idle {clock.Elapsed.TotalMilliseconds,5:N0} ms, input waited <= {worst?.Invoke().TotalMilliseconds ?? double.NaN,4:N0} ms, alloc {(GC.GetTotalAllocatedBytes() - allocated) / 1048576.0:N1} MB, GC pause {(GC.GetTotalPauseDuration() - paused).TotalMilliseconds:N0} ms"));

        var atOnce = Environment.GetEnvironmentVariable("HP_BENCH_OPEN") == "now";
        if (!atOnce)
        {
            WaitForStats();
        }

        var opened = clock.Elapsed.TotalMilliseconds;
        open();
        ready();
        WaitForStats();
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[home] open Battlegrounds {(atOnce ? "at once" : "with its stats built")}: {clock.Elapsed.TotalMilliseconds - opened,5:N0} ms, {clock.Elapsed.TotalMilliseconds,5:N0} ms from the start (stats came at {stats:N0} ms)"));

        void WaitForStats()
        {
            while (stats is null)
            {
                turn();
            }

            idle();
        }
    }
}
