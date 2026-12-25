using System.Windows;
using System.Windows.Controls;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Main.Pages;

/// <summary>
/// Battlegrounds: the player's own games, Solo or Duos (its data: <see cref="MainViewModel"/>). Same tree as the Avalonia
/// page.
/// </summary>
public partial class BattlegroundsPage : UserControl
{
    /// <summary>The top bar's part of the page, which only the stage's light fills; the first row of the page's grid.</summary>
    private const double TopBar = 52;

    public BattlegroundsPage()
    {
        InitializeComponent();
        Stage.Replay3DSetupRequested += () => Replay3DSetupRequested?.Invoke();
    }

    /// <summary>The stage's 3D button while the board is not downloaded: Settings, Data at the 3D replay.</summary>
    public event Action? Replay3DSetupRequested;

    /// <summary>The page's whole height, for a render that shows all of it.</summary>
    internal double FullHeight => TopBar + Scroller.ExtentHeight;

    /// <summary>The page fits its width before it is measured: SizeChanged would lay it out twice, first in the old look.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (double.IsFinite(constraint.Width))
        {
            Fit(constraint.Width);
        }

        return base.MeasureOverride(constraint);
    }

    private void Fit(double width)
    {
        var side = PageWidth.Fit(this, width);
        Stage.Fit(PageWidth.GetIsNarrow(this), PageWidth.GetIsSmall(this), side);
        Choices.Margin = new Thickness(side - 12, 0, side, 8);
        BgStats.Margin = new Thickness(side, 0, side, 64);
    }

    private void OnHeadSized(object sender, SizeChangedEventArgs e) => StageLight.Height = TopBar + e.NewSize.Height;

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object sender, ScrollChangedEventArgs e) => StageShift.Y = -e.VerticalOffset;
}
