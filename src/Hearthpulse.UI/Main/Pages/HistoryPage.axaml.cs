using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Pages;

/// <summary>
/// The history: the mode filter, the search and the replay library (its data: <see cref="MainViewModel"/>). The view keeps
/// the state that outlives it and reaches the named parts it switches through this control.
/// </summary>
public partial class HistoryPage : UserControl
{
    public HistoryPage()
    {
        InitializeComponent();
        LibraryView.SearchCleared += () => SearchBox.Focus();
        // Tunnel: Esc reaches this handler before the box itself.
        SearchBox.AddHandler(KeyDownEvent, OnSearchKey, RoutingStrategies.Tunnel);
        SizeChanged += (_, e) => PageWidth.Fit(Body, e.NewSize.Width);
    }

    /// <summary>Ctrl+F: the search box takes the focus with its text selected.</summary>
    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    /// <summary>Esc in the search box clears its text (the result filter stays); an empty box lets Esc go on.</summary>
    private void OnSearchKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && SearchBox.Text is { Length: > 0 })
        {
            SearchBox.Text = string.Empty;
            e.Handled = true;
        }
    }

    /// <summary>The box's ✕: the text goes, the focus stays in the box.</summary>
    private void OnClearSearchText(object? sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
        SearchBox.Focus();
    }
}
