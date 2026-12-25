using Avalonia.Controls;
using Avalonia.Media;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Pages;

/// <summary>The Recap page (docs/wrapped-page.md): the player's month or year. Its data: <see cref="MainViewModel"/>.</summary>
public partial class WrappedPage : UserControl
{
    /// <summary>The top bar's part of the page, which only the stage's light fills; the first row of the page's grid.</summary>
    private const double TopBar = 52;

    private readonly TranslateTransform _stageShift = new();

    public WrappedPage()
    {
        InitializeComponent();
        StageLightPicture.RenderTransform = _stageShift;
        SizeChanged += (_, e) => PageWidth.Fit(Table, e.NewSize.Width);
    }

    private void OnHeadSized(object? sender, SizeChangedEventArgs e) => StageLight.Height = TopBar + e.NewSize.Height;

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object? sender, ScrollChangedEventArgs e) => _stageShift.Y = -Scroller.Offset.Y;
}
