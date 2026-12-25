using System.Windows;
using System.Windows.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;

namespace Hearthpulse.App.Main.Pages;

/// <summary>Tavern Brawl: this week's Brawl on the stage (its data: <see cref="MainViewModel"/>). Same tree as the Avalonia page.</summary>
public partial class BrawlPageView : UserControl
{
    public BrawlPageView() => InitializeComponent();

    /// <summary>The page's whole height, for a render that shows all of it.</summary>
    internal double FullHeight => StageLighting.TopBar + Scroller.ExtentHeight;

    /// <summary>The page fits its width before it is measured: SizeChanged would lay it out twice, first in the old look.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (double.IsFinite(constraint.Width))
        {
            var side = PageWidth.Fit(this, constraint.Width);
            Stage.Margin = new Thickness(side, 16, side, 32);
            Body.Margin = new Thickness(side, 0, side, 64);
        }

        var size = base.MeasureOverride(constraint);
        return StageLighting.Reach(StageLight, Head) ? base.MeasureOverride(constraint) : size;
    }

    /// <summary>The stage grew or shrank at the same width: another week's article.</summary>
    private void OnHeadSized(object sender, SizeChangedEventArgs e) => StageLighting.Reach(StageLight, Head);

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object sender, ScrollChangedEventArgs e) => StageShift.Y = -e.VerticalOffset;
}
