using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.UI.Behaviors;
using Hearthpulse.UI.Main.Home;

namespace Hearthpulse.UI.Main;

/// <summary>
/// Where the keyboard focus goes around the pages that stand over another (WCAG 2.4.3; the card page has its own rules in
/// MainView.CardFocus.cs): a deck or a match page takes it to its Back button, and closing one, or the setup wizard,
/// gives it back to the row or button it was opened from.
/// </summary>
public partial class MainView
{
    private readonly FocusRecovery<Button> _deckOrigin = new(RowTree.Instance);
    private readonly FocusRecovery<Button> _matchOrigin = new(RowTree.Instance);
    private readonly FocusRecovery<Button> _setupOrigin = new(RowTree.Instance);

    private Visual? FocusedVisual => TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;

    /// <summary>The focus moves with its ring only for a player on the keyboard: a page opened by a click shows none.</summary>
    private NavigationMethod RingAsNow => FocusedVisual is StyledElement focused && focused.Classes.Contains(":focus-visible")
        ? NavigationMethod.Tab : NavigationMethod.Unspecified;

    /// <summary>A page is about to open over the shown one: the button with the focus is where it was opened from.</summary>
    private void RememberOrigin(FocusRecovery<Button> origin)
    {
        origin.Take();
        if (FocusedVisual is Button { IsEffectivelyVisible: true } button)
        {
            // Home's games are lists by day in one list of days: a refresh builds the days again, so the outer one is kept.
            origin.Remember(button, button.GetVisualAncestors().OfType<ItemsControl>().FirstOrDefault(list => list.DataContext is not HomeDay));
        }
    }

    private static void FocusPageBack(Func<InputElement?> back, NavigationMethod ring) =>
        Dispatcher.UIThread.Post(() => back()?.Focus(ring), DispatcherPriority.Loaded);

    /// <summary>
    /// The page has closed. <paramref name="hadFocus"/>: the focus was on it or lost, so it goes back; a focus the player
    /// has moved elsewhere (a sidebar button) stays. After the layout, when a list built again has its rows.
    /// </summary>
    private void ReturnFocus(FocusRecovery<Button> recovery, bool hadFocus, NavigationMethod ring)
    {
        var origin = recovery.Take();
        if (hadFocus)
        {
            Dispatcher.UIThread.Post(
                () => (recovery.Resolve(origin) ?? (InputElement)PageButtons[MainViewModel.NavIndex(MainViewModel.NavPages, CurrentPage)]).Focus(ring),
                DispatcherPriority.Loaded);
        }
    }

    /// <summary>The rows that open a page: a list's items are the first button of each row, its key the row's own.</summary>
    private sealed class RowTree : IFocusTree<Button>
    {
        public static RowTree Instance { get; } = new();

        public bool IsUsable(Button element) => element.IsEffectivelyEnabled && Controls.CardLink.FocusTree.Instance.IsUsable(element);

        public IReadOnlyList<Button> ItemsOf(object collection) => collection is ItemsControl { IsEffectivelyVisible: true } list
            ? [.. list.GetRealizedContainers().SelectMany(RowsOf)]
            : [];

        /// <summary>A row's button; the buttons of all its games for a day of Home's.</summary>
        private IEnumerable<Button> RowsOf(Control row) =>
            row.DataContext is HomeDay && row.FindDescendantOfType<ItemsControl>() is { } games ? ItemsOf(games)
            : row.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Take(1);

        public string? KeyOf(Button element) => RowKeys.Of(element.DataContext);
    }
}
