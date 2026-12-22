using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Behaviors;
using Hearthpulse.App.Main.Home;

namespace Hearthpulse.App.Main;

/// <summary>
/// Where the keyboard focus goes around the pages that stand over another (WCAG 2.4.3; the card page has its own rules in
/// MainWindow.CardFocus.cs): a deck or a match page takes it to its Back button, and closing one, or the setup wizard,
/// gives it back to the row or button it was opened from.
/// </summary>
public partial class MainWindow
{
    private readonly FocusRecovery<ButtonBase> _deckOrigin = new(RowTree.Instance);
    private readonly FocusRecovery<ButtonBase> _matchOrigin = new(RowTree.Instance);
    private readonly FocusRecovery<ButtonBase> _setupOrigin = new(RowTree.Instance);

    /// <summary>A page is about to open over the shown one: the button with the focus is where it was opened from.</summary>
    private void RememberOrigin(FocusRecovery<ButtonBase> origin)
    {
        origin.Take();
        if (System.Windows.Input.FocusManager.GetFocusedElement(this) is ButtonBase { IsVisible: true } button)
        {
            origin.Remember(button, ItemsOwner(button));
        }
    }

    private void FocusPageBack(Func<ButtonBase?> back) => _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
    {
        if (back() is { } button)
        {
            Take(button);
        }
    });

    /// <summary>
    /// The page has closed. <paramref name="hadFocus"/>: the focus was on it or lost, so it goes back; a focus the player
    /// has moved elsewhere (a sidebar button) stays. After the layout, when a list built again has its rows.
    /// </summary>
    private void ReturnFocus(FocusRecovery<ButtonBase> recovery, bool hadFocus)
    {
        var origin = recovery.Take();
        if (hadFocus)
        {
            _ = Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => Take(recovery.Resolve(origin) ?? PageButtons[MainViewModel.NavIndex(MainViewModel.NavPages, CurrentPage)]));
        }
    }

    private static ItemsControl? ItemsOwner(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            // Home's games are lists by day in one list of days: a refresh builds the days again, so the outer one is kept.
            if (parent is ItemsControl list and not { DataContext: HomeDay })
            {
                return list;
            }
        }

        return null;
    }

    /// <summary>The rows that open a page: a list's items are the first button of each row, its key the row's own.</summary>
    private sealed class RowTree : IFocusTree<ButtonBase>
    {
        public static RowTree Instance { get; } = new();

        public bool IsUsable(ButtonBase element) => Controls.CardLink.FocusTree.Instance.IsUsable(element);

        public IReadOnlyList<ButtonBase> ItemsOf(object collection) => collection is ItemsControl { IsVisible: true } list
            ? [.. Enumerable.Range(0, list.Items.Count).Select(i => list.ItemContainerGenerator.ContainerFromIndex(i)).OfType<Visual>().SelectMany(RowsOf)]
            : [];

        public string? KeyOf(ButtonBase element) => RowKeys.Of(element.DataContext);

        /// <summary>A row's button; the buttons of all its games for a day of Home's.</summary>
        private IEnumerable<ButtonBase> RowsOf(Visual row) =>
            row is FrameworkElement { DataContext: HomeDay } && First<ItemsControl>(row) is { } games ? ItemsOf(games)
            : First<ButtonBase>(row) is { } button ? [button]
            : [];

        private static T? First<T>(DependencyObject row)
            where T : UIElement
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(row); i++)
            {
                var child = VisualTreeHelper.GetChild(row, i);
                if ((child as T ?? First<T>(child)) is { IsVisible: true } found)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
