using Avalonia.Controls;
using Avalonia.Media;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Pages;

/// <summary>
/// Standard and Wild: the player's own decks and stats (its data: <see cref="MainViewModel"/>). Same tree as the WPF
/// page.
/// </summary>
public partial class ConstructedPageView : UserControl
{
    /// <summary>The top bar's part of the page, which only the stage's light fills; the first row of the page's grid.</summary>
    private const double TopBar = 52;

    private readonly TranslateTransform _stageShift = new();

    public ConstructedPageView()
    {
        InitializeComponent();
        StageLightPicture.RenderTransform = _stageShift;
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    private void Fit(double width)
    {
        PageWidth.Fit(Table, width);
        Stage.Fit(width < PageWidth.Narrow, width < PageWidth.Small);
    }

    private void OnHeadSized(object? sender, SizeChangedEventArgs e) => StageLight.Height = TopBar + e.NewSize.Height;

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object? sender, ScrollChangedEventArgs e) => _stageShift.Y = -Scroller.Offset.Y;
}
