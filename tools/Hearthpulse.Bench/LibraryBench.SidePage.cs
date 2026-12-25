using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Avalonia.VisualTree;
using AvaloniaPriority = Avalonia.Threading.DispatcherPriority;

namespace Hearthpulse.Bench;

/// <summary>
/// HP_BENCH_PAGE=Standard, Wild, Arena or Brawl: the page opened for the first time, the last 30 days and all time again
/// (Brawl has no period), the whole page scrolled to its end and back.
/// </summary>
internal static partial class LibraryBench
{
    private static void WpfSidePage(App.Main.MainWindow main, App.Main.MainViewModel vm, string name, int rounds)
    {
        // The pointer lies wherever the player left it: a tool tip opening under it costs a window and hides the page's own time.
        main.IsHitTestVisible = false;
        ScrollViewer? page = null;
        // The page's scroller is the widest one shown: the page trees of two builds differ in names.
        ScrollViewer Whole() => page ??= Shown(main).MaxBy(s => s.ActualWidth)!;
        Run(new Page(vm.RefreshAsync, () => Task.CompletedTask, f => Period(vm, name.StartsWith('A') ? vm.SetArenaPeriod : vm.SetCtPeriod, name, f), () => main.ShowPage(name),
            () => WpfBench.Pump(DispatcherPriority.Input), () => WpfBench.Pump(DispatcherPriority.Background), () => WpfBench.Pump(),
            () => (Whole().VerticalOffset, Whole().ScrollableHeight, 0), y => Whole().ScrollToVerticalOffset(y)), "WPF", rounds);
    }

    private static IEnumerable<ScrollViewer> Shown(System.Windows.DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var next = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            foreach (var found in Shown(next).Concat(next is ScrollViewer { IsVisible: true } scroller ? [scroller] : []))
            {
                yield return found;
            }
        }
    }

    private static void AvaloniaSidePage(UI.Main.MainView view, UI.Main.MainViewModel vm, string name, int rounds)
    {
        global::Avalonia.Controls.ScrollViewer? page = null;
        global::Avalonia.Controls.ScrollViewer Whole() => page ??= view.GetVisualDescendants().OfType<global::Avalonia.Controls.ScrollViewer>().Where(s => s.IsEffectivelyVisible).MaxBy(s => s.Bounds.Width)!;
        Run(new Page(vm.RefreshAsync, () => Task.CompletedTask, f => Period(vm, name.StartsWith('A') ? vm.SetArenaPeriod : vm.SetCtPeriod, name, f), () => view.ShowPage(name),
            () => Frame(AvaloniaPriority.Input), () => Frame(AvaloniaPriority.Background), () => Frame(AvaloniaPriority.SystemIdle),
            () => (Whole().Offset.Y, Whole().Extent.Height - Whole().Viewport.Height, 0), y => Whole().Offset = new global::Avalonia.Vector(0, y)), "Avalonia", rounds);
    }

    /// <summary>A period, done when its stats, built on a pool thread, are in: the first of the page's properties after the command.</summary>
    private static Task Period(INotifyPropertyChanged vm, ICommand command, string name, string filter)
    {
        if (name == "Brawl")
        {
            return Task.CompletedTask;
        }

        var arrived = new TaskCompletionSource();
        var prefix = name == "Arena" ? "Arena" : "Ct";
        command.Execute(filter == "All" ? "All" : "Month");
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName?.StartsWith(prefix, StringComparison.Ordinal) == true)
            {
                vm.PropertyChanged -= OnChanged;
                arrived.TrySetResult();
            }
        }

        vm.PropertyChanged += OnChanged;
        return arrived.Task;
    }
}
