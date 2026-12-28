using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Main.Decks;

/// <summary>The versions of the deck page (its data: <see cref="DeckDetailsViewModel"/>).</summary>
public partial class DeckVersionsView : UserControl
{
    /// <summary>The card diffs (of a version, of a merge suggestion) open when their rows were last built.</summary>
    private readonly HashSet<string> _openDiffs = new(StringComparer.Ordinal);

    public DeckVersionsView() => InitializeComponent();

    /// <summary>The name box has just been opened: brings it on screen and gives it the keyboard.</summary>
    internal void FocusName()
    {
        BringIntoView();
        _ = Dispatcher.BeginInvoke(() =>
        {
            NameBox.Focus();
            NameBox.SelectAll();
        });
    }

    /// <summary>
    /// A row's card diff was built: a diff toggled builds every row of its list anew. The one just opened comes in with a
    /// reveal (before its first frame: Loaded runs ahead of the render); the ones open before stay as they were.
    /// </summary>
    private void OnDiffLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement diff || DiffKey(diff.DataContext) is not { } key)
        {
            return;
        }

        if (diff.Visibility != Visibility.Visible)
        {
            _openDiffs.Remove(key);
        }
        else if (_openDiffs.Add(key))
        {
            Motion.Reveal(diff, Motion.TabRise);
        }
    }

    private static string? DiffKey(object? row) => row switch
    {
        DeckVersionRow version => "version:" + version.Key,
        DeckSuggestionRow suggestion => "suggestion:" + suggestion.SecondKey,
        _ => null,
    };

    /// <summary>Opens the ⋯ menu of the last version row (UI render check: not the main one when there are several); null without one.</summary>
    public ContextMenu? OpenLastVersionMenu()
    {
        if (MoreButtons(this).LastOrDefault() is not { ContextMenu: { } menu } button)
        {
            return null;
        }

        OpenMenu(button, menu);
        return menu;
    }

    /// <summary>A version row's ⋯ button: its context menu opens under it on a left click too.</summary>
    private void OnMore(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            OpenMenu(button, menu);
        }
    }

    private static void OpenMenu(Button button, ContextMenu menu)
    {
        menu.PlacementTarget = button;
        menu.Placement = PlacementMode.Bottom;
        menu.IsOpen = true;
    }

    private static IEnumerable<Button> MoreButtons(DependencyObject node)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is Button { ContextMenu: not null, IsVisible: true } button)
            {
                yield return button;
            }

            foreach (var found in MoreButtons(child))
            {
                yield return found;
            }
        }
    }
}
