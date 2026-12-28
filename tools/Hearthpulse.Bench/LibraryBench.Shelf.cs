using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using AvaloniaPriority = Avalonia.Threading.DispatcherPriority;

namespace Hearthpulse.Bench;

/// <summary>
/// HP_BENCH_PAGE=Deck, Wrapped, Collection or Achievements, on the data copy's own files: the page opened for the first
/// time, something chosen on it and undone (<see cref="Shelf"/>), the whole page scrolled to its end and back.
/// </summary>
internal static partial class LibraryBench
{
    private static string? ShelfPage => Environment.GetEnvironmentVariable("HP_BENCH_PAGE") is "Deck" or "Wrapped" or "Collection" or "Achievements" ? Environment.GetEnvironmentVariable("HP_BENCH_PAGE") : null;

    /// <summary>What a page is opened with, and what is chosen on it and undone: both wait for what is worked out on a pool thread.</summary>
    private sealed record Shelf(Action Open, Func<Task> Ready, Func<Task> There, Func<Task> Back);

    private static void WpfShelf(App.Main.MainWindow main, App.Main.MainViewModel vm, string name, int rounds)
    {
        main.IsHitTestVisible = false;
        vm.SetCollection(new Core.Collection.CollectionStore(AppPaths.Collection).Load());
        vm.SetCosmetics(new Core.Collection.CosmeticsStore(AppPaths.Cosmetics).Load());
        vm.SetAchievements(new Core.Progression.AchievementsStore(AppPaths.Achievements).Load());
        ScrollViewer? page = null;
        ScrollViewer Whole() => page ??= Shown(main).MaxBy(s => s.ActualWidth)!;
        Task Category(int index) => Chosen(() => vm.ShowAchievementCategory.Execute(vm.AchievementCategories[index].Key));

        Task Span(string span)
        {
            vm.SetWrappedSpan.Execute(span);
            return Until(vm, () => !vm.WrappedComputing);
        }

        var shelf = name switch
        {
            "Deck" => new Shelf(() => { main.ShowPage("Standard"); vm.OpenDeck.Execute(vm.Decks[0].Key); }, () => Until(vm.DeckPage, () => vm.DeckPage.Games.Count > 0),
                () => Matchup(vm.DeckPage, vm.DeckPage.SelectMatchup, vm.DeckPage.Matchups[0].Key), () => Matchup(vm.DeckPage, vm.DeckPage.ClearMatchup, null)),
            "Wrapped" => new Shelf(() => main.ShowPage(name), () => Until(vm, () => !vm.WrappedComputing), () => Span("Year"), () => Span("Month")),
            "Collection" => new Shelf(() => { main.ShowPage(name); vm.ShowCollectionTab("Cards"); vm.ShowCollectionFilter("Standard"); }, () => Until(vm, () => vm.CollectionCardsShown),
                () => Chosen(() => vm.ShowCollectionFilter("All")), () => Chosen(() => vm.ShowCollectionFilter("Standard"))),
            _ => new Shelf(() => main.ShowPage(name), () => Until(vm, () => vm.AchievementsShown), () => Category(1), () => Category(0)),
        };
        Run(new Page(vm.RefreshAsync, shelf.Ready, f => f == "All" ? shelf.Back() : shelf.There(), shelf.Open,
            () => WpfBench.Pump(DispatcherPriority.Input), () => WpfBench.Pump(DispatcherPriority.Background), () => WpfBench.Pump(),
            () => (Whole().VerticalOffset, Whole().ScrollableHeight, 0), y => Whole().ScrollToVerticalOffset(y)), "WPF", rounds);
    }

    private static void AvaloniaShelf(UI.Main.MainView view, UI.Main.MainViewModel vm, string name, int rounds)
    {
        vm.SetCollection(new Core.Collection.CollectionStore(AppPaths.Collection).Load());
        vm.SetCosmetics(new Core.Collection.CosmeticsStore(AppPaths.Cosmetics).Load());
        vm.SetAchievements(new Core.Progression.AchievementsStore(AppPaths.Achievements).Load());
        global::Avalonia.Controls.ScrollViewer? page = null;
        global::Avalonia.Controls.ScrollViewer Whole() => page ??= view.GetVisualDescendants().OfType<global::Avalonia.Controls.ScrollViewer>().Where(s => s.IsEffectivelyVisible).MaxBy(s => s.Bounds.Width)!;
        Task Category(int index) => Chosen(() => vm.ShowAchievementCategory.Execute(vm.AchievementCategories[index].Key));

        Task Span(string span)
        {
            vm.SetWrappedSpan.Execute(span);
            return Until(vm, () => !vm.WrappedComputing);
        }

        var shelf = name switch
        {
            "Deck" => new Shelf(() => { view.ShowPage("Standard"); vm.OpenDeck.Execute(vm.Decks[0].Key); }, () => Until(vm.DeckPage, () => vm.DeckPage.Games.Count > 0),
                () => Matchup(vm.DeckPage, vm.DeckPage.SelectMatchup, vm.DeckPage.Matchups[0].Key), () => Matchup(vm.DeckPage, vm.DeckPage.ClearMatchup, null)),
            "Wrapped" => new Shelf(() => view.ShowPage(name), () => Until(vm, () => !vm.WrappedComputing), () => Span("Year"), () => Span("Month")),
            "Collection" => new Shelf(() => { view.ShowPage(name); vm.ShowCollectionTab("Cards"); vm.ShowCollectionFilter("Standard"); }, () => Until(vm, () => vm.CollectionCardsShown),
                () => Chosen(() => vm.ShowCollectionFilter("All")), () => Chosen(() => vm.ShowCollectionFilter("Standard"))),
            _ => new Shelf(() => view.ShowPage(name), () => Until(vm, () => vm.AchievementsShown), () => Category(1), () => Category(0)),
        };
        Run(new Page(vm.RefreshAsync, shelf.Ready, f => f == "All" ? shelf.Back() : shelf.There(), shelf.Open,
            () => Frame(AvaloniaPriority.Input), () => Frame(AvaloniaPriority.Background), () => Frame(AvaloniaPriority.SystemIdle),
            () => (Whole().Offset.Y, Whole().Extent.Height - Whole().Viewport.Height, 0), y => Whole().Offset = new global::Avalonia.Vector(0, y)), "Avalonia", rounds);
    }

    private static Task Chosen(Action choose)
    {
        choose();
        return Task.CompletedTask;
    }

    /// <summary>Done when the page's rows, built on a pool thread, are in.</summary>
    private static Task Matchup(INotifyPropertyChanged deck, System.Windows.Input.ICommand command, string? key)
    {
        var arrived = Changed(deck, "Games");
        command.Execute(key);
        return arrived;
    }

    private static Task Changed(INotifyPropertyChanged model, string property)
    {
        var arrived = new TaskCompletionSource();
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == property)
            {
                model.PropertyChanged -= OnChanged;
                arrived.TrySetResult();
            }
        }

        model.PropertyChanged += OnChanged;
        return arrived.Task;
    }

    private static Task Until(INotifyPropertyChanged model, Func<bool> ready)
    {
        if (ready())
        {
            return Task.CompletedTask;
        }

        var arrived = new TaskCompletionSource();
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (ready())
            {
                model.PropertyChanged -= OnChanged;
                arrived.TrySetResult();
            }
        }

        model.PropertyChanged += OnChanged;
        return arrived.Task;
    }
}
