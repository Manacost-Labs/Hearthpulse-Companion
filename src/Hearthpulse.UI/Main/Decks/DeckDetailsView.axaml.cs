using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Interactivity;
using Avalonia;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Decks;

/// <summary>The deck page (its data: <see cref="DeckDetailsViewModel"/>). Same tree as the WPF page.</summary>
public partial class DeckDetailsView : UserControl
{
    public DeckDetailsView()
    {
        InitializeComponent();
        Page.Children.Remove(DeckActions);
        // On the stage they would read its game
        DeckActions.Bind(DataContextProperty, this.GetObservable(DataContextProperty));
        Stage.AddActions(DeckActions);
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    /// <summary>Shows the hover card of one chart point (the UI render check uses it; -1 hides it).</summary>
    public void HoverGame(int index)
    {
        // The chart sits under «Подробнее»: a hover opens it, the end of a hover (-1) closes it again.
        DeckMore.IsChecked = index >= 0;
        WinRateChart.HoverIndex = index;
    }

    /// <summary>The versions, so the UI render check can crop them.</summary>
    public DeckVersionsView Versions => VersionsBlock;

    private void Fit(double width)
    {
        var side = PageWidth.Fit(Table, width);
        Stage.Fit(width < PageWidth.Narrow, width < PageWidth.Small);
        BackButton.Margin = new Thickness(side - 8, 0, 0, 0);
    }

    /// <summary>The stage's pencil: opens the name box over the versions and focuses it.</summary>
    private void OnRename(object? sender, RoutedEventArgs e)
    {
        if (DataContext is DeckDetailsViewModel page)
        {
            page.StartRename.Execute(null);
            VersionsBlock.FocusName();
        }
    }
}
