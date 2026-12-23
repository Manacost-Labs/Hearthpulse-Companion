using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Pages;

/// <summary>
/// The Home page of the main view (its data: <see cref="MainViewModel"/>). Its buttons ask the view for what only the
/// view does: the log import, arranging the overlay, opening History and the 3D replay's setting.
/// </summary>
public partial class OverviewPage : UserControl
{
    /// <summary>The top bar's part of the page, which only the stage's light fills; the first row of the page's grid.</summary>
    private const double TopBar = 52;

    /// <summary>The overlay is on: bound by the view to its switch.</summary>
    public static readonly StyledProperty<bool> OverlayOnProperty = AvaloniaProperty.Register<OverviewPage, bool>(nameof(OverlayOn), true);

    private readonly TranslateTransform _stageShift = new();

    public OverviewPage()
    {
        InitializeComponent();
        StageLight.RenderTransform = _stageShift;
        Stage.Replay3DSetupRequested += () => Replay3DSetupRequested?.Invoke();
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    public bool OverlayOn { get => GetValue(OverlayOnProperty); set => SetValue(OverlayOnProperty, value); }

    /// <summary>"Import" of the first steps.</summary>
    public event Action? ImportRequested;

    /// <summary>"Arrange panels" of the first steps.</summary>
    public event Action? ArrangeRequested;

    /// <summary>"All games" under the last ones.</summary>
    public event Action? HistoryRequested;

    /// <summary>The stage's 3D button while the board is not downloaded: Settings → Data at the 3D replay.</summary>
    public event Action? Replay3DSetupRequested;

    private void Fit(double width)
    {
        PageWidth.Fit(Home, width);
        Stage.Fit(width < PageWidth.Narrow, width < PageWidth.Small);
    }

    private void OnStageSized(object? sender, SizeChangedEventArgs e) => StageLight.Height = TopBar + e.NewSize.Height;

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object? sender, ScrollChangedEventArgs e) => _stageShift.Y = -Scroller.Offset.Y;

    private void OnImport(object? sender, RoutedEventArgs e) => ImportRequested?.Invoke();

    private void OnArrange(object? sender, RoutedEventArgs e) => ArrangeRequested?.Invoke();

    private void OnViewHistory(object? sender, RoutedEventArgs e) => HistoryRequested?.Invoke();
}
