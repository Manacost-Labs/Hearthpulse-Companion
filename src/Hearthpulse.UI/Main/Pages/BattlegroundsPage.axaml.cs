using Avalonia.Controls;
using Avalonia.Media;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Pages;

/// <summary>
/// Battlegrounds: the player's own games, Solo or Duos (its data: <see cref="MainViewModel"/>). Same tree as the WPF
/// page.
/// </summary>
public partial class BattlegroundsPage : UserControl
{
    /// <summary>The top bar's part of the page, which only the stage's light fills; the first row of the page's grid.</summary>
    private const double TopBar = 52;

    private readonly TranslateTransform _stageShift = new();

    public BattlegroundsPage()
    {
        InitializeComponent();
        StageLightPicture.RenderTransform = _stageShift;
        Stage.Replay3DSetupRequested += () => Replay3DSetupRequested?.Invoke();
        SizeChanged += (_, e) => Fit(e.NewSize.Width);
    }

    /// <summary>The stage's 3D button while the board is not downloaded: Settings, Data at the 3D replay.</summary>
    public event Action? Replay3DSetupRequested;

    private void Fit(double width)
    {
        PageWidth.Fit(Table, width);
        Stage.Fit(width < PageWidth.Narrow, width < PageWidth.Small);
    }

    private void OnHeadSized(object? sender, SizeChangedEventArgs e) => StageLight.Height = TopBar + e.NewSize.Height;

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object? sender, ScrollChangedEventArgs e) => _stageShift.Y = -Scroller.Offset.Y;
}
