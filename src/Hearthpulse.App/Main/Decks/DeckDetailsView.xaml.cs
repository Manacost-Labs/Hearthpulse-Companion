using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Main.Decks;

/// <summary>The deck page (its data: <see cref="DeckDetailsViewModel"/>). Same tree as the Avalonia page.</summary>
public partial class DeckDetailsView : UserControl
{
    public DeckDetailsView()
    {
        InitializeComponent();
        ((Panel)Content).Children.Remove(DeckActions);
        // On the stage they would read its game
        DeckActions.SetBinding(DataContextProperty, new Binding(nameof(DataContext)) { Source = this });
        Stage.AddActions(DeckActions);
    }

    /// <summary>The win-rate chart, so the UI render check can show a hover card.</summary>
    public Controls.StatsLineChart Chart => WinRateChart;

    /// <summary>Opens or closes «Подробнее» (the charts), so the UI render check can show the chart.</summary>
    public void ShowMore(bool open) => DeckMore.IsChecked = open;

    /// <summary>The versions, so the UI render check can crop them.</summary>
    public DeckVersionsView Versions => VersionsBlock;

    /// <summary>The page takes its look from its width in the same layout.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (double.IsFinite(constraint.Width))
        {
            var side = PageWidth.Fit(this, constraint.Width);
            Stage.Fit(PageWidth.GetIsNarrow(this), PageWidth.GetIsSmall(this), side);
            BackButton.Margin = new Thickness(side - 8, 0, 0, 0);
            Body.Margin = new Thickness(side, 0, side, 64);
        }

        return base.MeasureOverride(constraint);
    }

    /// <summary>The stage's pencil: opens the name box over the versions and focuses it.</summary>
    private void OnRename(object sender, RoutedEventArgs e)
    {
        if (DataContext is DeckDetailsViewModel page)
        {
            page.StartRename.Execute(null);
            VersionsBlock.FocusName();
        }
    }
}
