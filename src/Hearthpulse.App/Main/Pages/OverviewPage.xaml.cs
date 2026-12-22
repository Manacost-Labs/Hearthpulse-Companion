using System.Windows;
using System.Windows.Controls;

namespace Hearthpulse.App.Main.Pages;

/// <summary>
/// The Home page of the main window (its data: <see cref="MainViewModel"/>). Its buttons ask the window for what only
/// the window does: the log import, arranging the overlay, opening History and the 3D replay's setting.
/// </summary>
public partial class OverviewPage : UserControl
{
    /// <summary>The page is narrow under this width: smaller tables and tokens, the time in a row's caption.</summary>
    public const double NarrowWidth = 950;

    /// <summary>Under this a row's table and the stage's buttons take lines of their own (the smallest window at 120 %).</summary>
    public const double SmallWidth = 720;

    /// <summary>The top bar's part of the page, which only the stage's light fills; the first row of the page's grid.</summary>
    private const double TopBar = 52;

    /// <summary>Inherited by the rows: a binding of theirs to the page would look for it up the tree, seven times a row.</summary>
    public static readonly DependencyProperty IsNarrowProperty = DependencyProperty.RegisterAttached(
        nameof(IsNarrow), typeof(bool), typeof(OverviewPage), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>Under <see cref="SmallWidth"/>; inherited as <see cref="IsNarrowProperty"/> is.</summary>
    public static readonly DependencyProperty IsSmallProperty = DependencyProperty.RegisterAttached(
        nameof(IsSmall), typeof(bool), typeof(OverviewPage), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The overlay is on: bound by the window to its switch.</summary>
    public static readonly DependencyProperty OverlayOnProperty = DependencyProperty.Register(
        nameof(OverlayOn), typeof(bool), typeof(OverviewPage), new PropertyMetadata(true));

    public OverviewPage()
    {
        InitializeComponent();
        Stage.Replay3DSetupRequested += () => Replay3DSetupRequested?.Invoke();
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    public bool IsNarrow { get => (bool)GetValue(IsNarrowProperty); private set => SetValue(IsNarrowProperty, value); }

    public static bool GetIsNarrow(DependencyObject element) => (bool)element.GetValue(IsNarrowProperty);

    public static void SetIsNarrow(DependencyObject element, bool value) => element.SetValue(IsNarrowProperty, value);

    public bool IsSmall { get => (bool)GetValue(IsSmallProperty); private set => SetValue(IsSmallProperty, value); }

    public static bool GetIsSmall(DependencyObject element) => (bool)element.GetValue(IsSmallProperty);

    public static void SetIsSmall(DependencyObject element, bool value) => element.SetValue(IsSmallProperty, value);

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
    internal double FullHeight => TopBar + Scroller.ExtentHeight;

    private void Fit(double width)
    {
        IsNarrow = width < NarrowWidth;
        IsSmall = width < SmallWidth;
        var side = IsSmall ? 16 : IsNarrow ? 24 : 40;
        Stage.Fit(IsNarrow, IsSmall, side);
        Body.Margin = new Thickness(side, 0, side, Body.Margin.Bottom);
    }

    private void OnStageSized(object sender, SizeChangedEventArgs e) => StageLight.Height = TopBar + e.NewSize.Height;

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object sender, ScrollChangedEventArgs e) => StageShift.Y = -e.VerticalOffset;

    private void OnImport(object sender, RoutedEventArgs e) => ImportRequested?.Invoke();

    private void OnArrange(object sender, RoutedEventArgs e) => ArrangeRequested?.Invoke();

    private void OnViewHistory(object sender, RoutedEventArgs e) => HistoryRequested?.Invoke();
}
