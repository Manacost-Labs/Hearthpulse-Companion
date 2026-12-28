using System.Windows;
using System.Windows.Controls;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Main.Cards;

/// <summary>The card page of the main window (docs/card-page.md); its data is <see cref="CardPageViewModel"/>.</summary>
public partial class CardPageView : UserControl
{
    public CardPageView()
    {
        InitializeComponent();
    }

    /// <summary>The sections, top to bottom, so the UI render check and the tests can find them.</summary>
    public IReadOnlyList<FrameworkElement> Sections => [StatsBlock, ArchetypesBlock, MulliganBlock, MineBlock];

    /// <summary>The page takes its look from its width in the same layout.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (double.IsFinite(constraint.Width))
        {
            var side = PageWidth.Fit(this, constraint.Width);
            BackButton.Margin = new Thickness(side - 8, 0, 0, 16);
            Body.Margin = new Thickness(side, 0, side, 64);
        }

        return base.MeasureOverride(constraint);
    }
}
