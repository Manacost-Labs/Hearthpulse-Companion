using Avalonia;
using Avalonia.Controls;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Cards;

/// <summary>The card page of the main view (docs/card-page.md); its data is <see cref="CardPageViewModel"/>.</summary>
public partial class CardPageView : UserControl
{
    public CardPageView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => BackButton.Margin = new Thickness(PageWidth.Fit(Table, e.NewSize.Width) - 8, 0, 0, 16);
    }

    /// <summary>The sections, top to bottom, so the UI render check and the tests can find them.</summary>
    public IReadOnlyList<Control> Sections => [StatsBlock, ArchetypesBlock, MulliganBlock, MineBlock];
}
