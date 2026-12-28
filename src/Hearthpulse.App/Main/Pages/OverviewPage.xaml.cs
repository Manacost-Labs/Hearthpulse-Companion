using System.Windows;
using System.Windows.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;

namespace Hearthpulse.App.Main.Pages;

/// <summary>
/// The Home page of the main window (its data: <see cref="MainViewModel"/>). Its buttons ask the window for what only
/// the window does: the log import, arranging the overlay, opening History and the 3D replay's setting.
/// </summary>
public partial class OverviewPage : UserControl
{
    /// <summary>The overlay is on: bound by the window to its switch.</summary>
    public static readonly DependencyProperty OverlayOnProperty = DependencyProperty.Register(
        nameof(OverlayOn), typeof(bool), typeof(OverviewPage), new PropertyMetadata(true));

    public OverviewPage()
    {
        TraceStart.Mark("OverviewPageBegin");
        InitializeComponent();
        TraceStart.Mark("OverviewPageEnd");
        Stage.Replay3DSetupRequested += () => Replay3DSetupRequested?.Invoke();
    }

    public bool OverlayOn { get => (bool)GetValue(OverlayOnProperty); set => SetValue(OverlayOnProperty, value); }

    /// <summary>"Import" of the first steps.</summary>
    public event Action? ImportRequested;

    /// <summary>"Arrange panels" of the first steps.</summary>
    public event Action? ArrangeRequested;

    /// <summary>"All games" under the last ones.</summary>
    public event Action? HistoryRequested;

    /// <summary>The stage's 3D button while the board is not downloaded: Settings → Data at the 3D replay.</summary>
    public event Action? Replay3DSetupRequested;

    /// <summary>The page's whole height, for a render that shows all of it.</summary>
    internal double FullHeight => StageLighting.TopBar + Scroller.ExtentHeight;

    /// <summary>The page fits its width before it is measured: SizeChanged would lay it out twice, first in the old look.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (double.IsFinite(constraint.Width))
        {
            Fit(constraint.Width);
        }

        var size = base.MeasureOverride(constraint);
        return StageLighting.Reach(StageLight, Stage) ? base.MeasureOverride(constraint) : size;
    }

    private void Fit(double width)
    {
        var side = PageWidth.Fit(this, width);
        Stage.Fit(PageWidth.GetIsNarrow(this), PageWidth.GetIsSmall(this), side);
        Body.Margin = new Thickness(side, 0, side, Body.Margin.Bottom);
    }

    /// <summary>The stage grew or shrank at the same width: another game on it, no games.</summary>
    private void OnStageSized(object sender, SizeChangedEventArgs e) => StageLighting.Reach(StageLight, Stage);

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object sender, ScrollChangedEventArgs e) => StageShift.Y = -e.VerticalOffset;

    private void OnImport(object sender, RoutedEventArgs e) => ImportRequested?.Invoke();

    private void OnArrange(object sender, RoutedEventArgs e) => ArrangeRequested?.Invoke();

    private void OnViewHistory(object sender, RoutedEventArgs e) => HistoryRequested?.Invoke();
}
