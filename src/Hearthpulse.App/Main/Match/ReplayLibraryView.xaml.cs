using System.Collections.Specialized;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Hearthpulse.App.Behaviors;
using Hearthpulse.App.Controls;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Microsoft.Win32;

namespace Hearthpulse.App.Main.Match;

/// <summary>
/// The History page as the replay library. The platform parts live here: the file picker of Import, Ctrl+V (the window
/// calls <see cref="PasteFromClipboard"/>), scrolling to a selected card. Share's copy and an upload's link go to the
/// clipboard in the main window (MainWindow.Clipboard.cs): the match page's header shares too.
/// </summary>
public partial class ReplayLibraryView : UserControl
{
    private ReplayLibraryViewModel? _model;

    /// <summary>The empty state's "Clear search": its button is gone, the page's search box takes the focus.</summary>
    internal event Action? SearchCleared;

    public ReplayLibraryView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as ReplayLibraryViewModel, IsLoaded);
        Loaded += (_, _) => Attach(DataContext as ReplayLibraryViewModel, listen: true);
        Unloaded += (_, _) => Attach(DataContext as ReplayLibraryViewModel, listen: false);
        // Before the list: its items take no focus, so it would not move between them.
        List.PreviewKeyDown += OnListKey;
    }

    /// <summary>
    /// The keyboard in the list (review m3). The list is one Tab stop and its items take no focus: Up and Down move from
    /// game to game (the next one scrolled into view), Right goes on along the game's table and then its own buttons, Left
    /// goes back, Esc puts an open card away, then returns to the game; Enter opens it. S, Shift+S, Delete and O act on the game (<see cref="ReplayLibraryViewModel.HandleCardKey"/>);
    /// Delete's question takes the focus on "No", Esc cancels it, and an answer (Enter) brings the focus back to the game.
    /// </summary>
    private void OnListKey(object sender, KeyEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement current && ListKey(current, e.Key, Keyboard.Modifiers))
        {
            e.Handled = true;
        }
    }

    /// <summary>What <see cref="OnListKey"/> does with <paramref name="key"/> on <paramref name="current"/>; true when it took the key.</summary>
    internal bool ListKey(FrameworkElement current, Key key, ModifierKeys modifiers)
    {
        if (current is not { DataContext: LibraryCard card } || _model is not { } model
            || (modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0)
        {
            return false;
        }

        var plain = modifiers == ModifierKeys.None;
        var item = List.ItemContainerGenerator.ContainerFromItem(card);
        var buttons = item is null ? [] : Buttons(item).Where(b => b.IsVisible && b.IsEnabled).ToList();
        var table = item is null ? null : Within<HoverStrip>(item).FirstOrDefault(s => s.IsVisible);
        var inTable = table is not null && ReferenceEquals(System.Windows.Media.VisualTreeHelper.GetParent(current), table);
        if (inTable && table!.Keeps(key))
        {
            // Another item of the table, the game's page (Enter), the open card (Esc): the table's own keys.
            return false;
        }

        var at = current is Button button ? buttons.IndexOf(button) : -1;
        // Up / Down between the games and Right / Left along a game's buttons: the shared list rule (docs/ui-behaviors.md).
        var nav = RovingFocus.ToNavKey(key);
        var toButton = at >= 0 ? ListNavigation.Target(at, nav, buttons.Count, Along) : -1;
        switch (key)
        {
            case Key.Up or Key.Down when plain:
                MoveToGame(card, nav);
                break;
            case Key.Right when plain && at == 0 && table?.ItemStop(last: false) is { } first:
                FocusOn(first);
                break;
            case Key.Left when plain && at == 1 && table?.ItemStop(last: true) is { } last:
                FocusOn(last);
                break;
            case Key.Right when plain && inTable && buttons.Count > 1:
                FocusOn(buttons[1]);
                break;
            case Key.Left or Key.Escape when plain && inTable:
                FocusOn(buttons.FirstOrDefault());
                break;
            case Key.Right when plain && toButton >= 0:
                FocusOn(buttons[toButton]);
                break;
            case Key.Left when plain && toButton >= 0 && toButton != at:
                FocusOn(buttons[toButton]);
                break;
            case Key.Escape when plain && card.Confirming:
                model.Cancel.Execute(card);
                FocusOn(buttons.FirstOrDefault());
                break;
            case Key.Escape when plain && at > 0:
                FocusOn(buttons[0]);
                break;
            case Key.Enter or Key.Space when plain && card.Confirming && at >= buttons.Count - 2 && at > 0 && current is Button answer:
                // "Yes" or "No" of the question: answered, the focus goes back to the game (or to the one now in its place).
                var index = List.Items.IndexOf(card);
                answer.Command?.Execute(answer.CommandParameter);
                List.UpdateLayout();
                FocusGameAt(List.Items.Contains(card) ? List.Items.IndexOf(card) : Math.Min(index, List.Items.Count - 1));
                break;
            default:
                if (!model.HandleCardKey(card, key.ToString(), shift: !plain))
                {
                    return false;
                }

                if (card.Confirming)
                {
                    // The question shows in the card: focus goes to its "No", the safe answer.
                    List.UpdateLayout();
                    if (List.ItemContainerGenerator.ContainerFromItem(card) is DependencyObject asked)
                    {
                        FocusOn(Buttons(asked).LastOrDefault(b => b.IsVisible));
                    }
                }

                break;
        }

        return true;
    }

    /// <summary>Up / Down move between the games; at either end the focus stays. Home / End stay the list's own.</summary>
    private static readonly ListNavigationOptions Between = ListNavigationOptions.Vertical with { HomeEnd = false };

    /// <summary>Right / Left move along a game's buttons and stop at the last and at the game itself.</summary>
    private static readonly ListNavigationOptions Along = ListNavigationOptions.Horizontal with { HomeEnd = false };

    private void MoveToGame(LibraryCard card, NavKey key)
    {
        var at = List.Items.IndexOf(card);
        var next = ListNavigation.Target(at, key, List.Items.Count, Between);
        if (next >= 0 && next != at)
        {
            FocusGameAt(next);
        }
    }

    private void FocusGameAt(int index)
    {
        if (index < 0 || index >= List.Items.Count)
        {
            return;
        }

        List.ScrollIntoView(List.Items[index]);
        List.UpdateLayout();
        if (List.ItemContainerGenerator.ContainerFromIndex(index) is DependencyObject item)
        {
            FocusOn(Buttons(item).FirstOrDefault());
        }
    }

    /// <summary>
    /// The focus on <paramref name="target"/>, kept in its focus scope as well: a window in the background takes no
    /// keyboard focus, and gives it to the scope's element when it is activated (a check reads it there too).
    /// </summary>
    private static void FocusOn(FrameworkElement? target)
    {
        if (target is null)
        {
            return;
        }

        target.Focus();
        FocusManager.SetFocusedElement(FocusManager.GetFocusScope(target), target);
    }

    /// <summary>A game's buttons in their order: the game itself (the card), then its own buttons and the question's.</summary>
    private static IEnumerable<Button> Buttons(DependencyObject parent) => Within<Button>(parent);

    private static IEnumerable<T> Within<T>(DependencyObject parent)
        where T : DependencyObject
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is T found)
            {
                yield return found;
            }

            foreach (var inner in Within<T>(child))
            {
                yield return inner;
            }
        }
    }

    /// <summary>"Clear search" of the empty state: the text and the result filter go, the focus goes to the page's box.</summary>
    private void OnClearSearch(object sender, RoutedEventArgs e)
    {
        _model?.ClearSearch.Execute(null);
        SearchCleared?.Invoke();
    }

    /// <summary>Imports the file on the clipboard, or the file whose path is there as text.</summary>
    public void PasteFromClipboard()
    {
        if (_model is not { } model)
        {
            return;
        }

        string? path = null;
        try
        {
            if (Clipboard.ContainsFileDropList())
            {
                path = Clipboard.GetFileDropList().Cast<string>().FirstOrDefault();
            }
            else if (Clipboard.ContainsText())
            {
                path = Clipboard.GetText().Trim().Trim('"');
            }
        }
        catch (ExternalException)
        {
            // Another program holds the clipboard: the same as nothing there.
        }

        model.PasteAsync(path).Forget("Replay paste");
    }

    /// <summary>
    /// Listens to the model only while the view is on screen: the model outlives a closed window, and a handler of
    /// its events would keep the window alive.
    /// </summary>
    private void Attach(ReplayLibraryViewModel? model, bool listen)
    {
        if (_model is not null)
        {
            _model.PickFileRequested -= OnPickFile;
            _model.ExportFileRequested -= OnExportFile;
        }

        _model = model;
        if (model is not null && listen)
        {
            model.PickFileRequested += OnPickFile;
            model.ExportFileRequested += OnExportFile;
        }
    }

    private void OnPickFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = Loc.T("Library.ImportTitle"),
            Filter = Loc.T("Library.ImportFilter") + "|*.hpr;*.log",
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            _model?.ImportPath(dialog.FileName);
        }
    }

    /// <summary>"Export to CSV": where the table goes; the model reads the history and writes the file off this thread.</summary>
    private void OnExportFile(string fileName)
    {
        var dialog = new SaveFileDialog
        {
            Title = Loc.T("Library.Export.Title"),
            Filter = Loc.T("Library.Export.Filter") + "|*.csv",
            DefaultExt = ".csv",
            AddExtension = true,
            FileName = fileName,
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            _model?.ExportTo(dialog.FileName).Forget("History export");
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (List.SelectedItem is { } card)
        {
            List.ScrollIntoView(card);
        }
    }
}
