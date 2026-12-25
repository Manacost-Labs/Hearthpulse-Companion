using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Main.Pages;

/// <summary>
/// The history: the mode filter, the search and the replay library (its data: <see cref="MainViewModel"/>). The window
/// keeps the state that outlives it and reaches the named parts it switches through this control.
/// </summary>
public partial class HistoryPage : UserControl
{
    public HistoryPage()
    {
        InitializeComponent();
        LibraryView.SearchCleared += () => SearchBox.Focus();
    }

    /// <summary>The page fits its width before it is measured: SizeChanged would lay it out twice, first in the old look.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (double.IsFinite(constraint.Width))
        {
            Fit(constraint.Width);
        }

        return base.MeasureOverride(constraint);
    }

    private void Fit(double width)
    {
        var side = PageWidth.Fit(this, width);
        Body.Margin = new Thickness(side, 0, side, 0);
    }

    /// <summary>Ctrl+F: the search box takes the focus with its text selected.</summary>
    public void FocusSearch()
    {
        SearchBox.Focus();
        SearchBox.SelectAll();
    }

    /// <summary>Esc in the search box clears its text (the result filter stays); an empty box lets Esc go on.</summary>
    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None && SearchBox.Text.Length > 0)
        {
            SearchBox.Text = string.Empty;
            e.Handled = true;
        }
    }

    /// <summary>The box's ✕: the text goes, the focus stays in the box.</summary>
    private void OnClearSearchText(object sender, RoutedEventArgs e)
    {
        SearchBox.Text = string.Empty;
        SearchBox.Focus();
    }
}
