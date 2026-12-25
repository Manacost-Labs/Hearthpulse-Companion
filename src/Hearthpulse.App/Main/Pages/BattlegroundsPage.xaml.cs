using System.Windows;
using System.Windows.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;

namespace Hearthpulse.App.Main.Pages;

/// <summary>
/// Battlegrounds: the player's own games, Solo or Duos (its data: <see cref="MainViewModel"/>). Same tree as the Avalonia
/// page.
/// </summary>
public partial class BattlegroundsPage : UserControl
{
    public BattlegroundsPage()
    {
        InitializeComponent();
        Stage.Replay3DSetupRequested += () => Replay3DSetupRequested?.Invoke();
    }

    /// <summary>The stage's 3D button while the board is not downloaded: Settings, Data at the 3D replay.</summary>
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
        return StageLighting.Reach(StageLight, Head) ? base.MeasureOverride(constraint) : size;
    }

    private void Fit(double width)
    {
        var side = PageWidth.Fit(this, width);
        Stage.Fit(PageWidth.GetIsNarrow(this), PageWidth.GetIsSmall(this), side);
        Choices.Margin = new Thickness(side - 12, 0, side, 8);
        BgStats.Margin = new Thickness(side, 0, side, 64);
    }

    /// <summary>The stage grew or shrank at the same width: another game on it, no games.</summary>
    private void OnHeadSized(object sender, SizeChangedEventArgs e) => StageLighting.Reach(StageLight, Head);

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object sender, ScrollChangedEventArgs e) => StageShift.Y = -e.VerticalOffset;
}
