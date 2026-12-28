using System.Windows;
using System.Windows.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;

namespace Hearthpulse.App.Main.Pages;

/// <summary>The Recap page (docs/wrapped-page.md): the player's month or year. Its data: <see cref="MainViewModel"/>.</summary>
public partial class WrappedPage : UserControl
{
    public WrappedPage() => InitializeComponent();

    /// <summary>The page's whole height, for a render that shows all of it.</summary>
    internal double FullHeight => StageLighting.TopBar + Scroller.ExtentHeight;

    internal void ScrollToTop() => Scroller.ScrollToTop();

    /// <summary>The page fits its width before it is measured: SizeChanged would lay it out twice, first in the old look.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (double.IsFinite(constraint.Width))
        {
            var side = PageWidth.Fit(this, constraint.Width);
            Choices.Margin = new Thickness(side - 12, 0, side, 12);
            RecapStage.Margin = new Thickness(side, 0, side, 24);
            Slides.Margin = new Thickness(side, 0, side, 64);
        }

        var size = base.MeasureOverride(constraint);
        return StageLighting.Reach(StageLight, Head) ? base.MeasureOverride(constraint) : size;
    }

    /// <summary>The stage grew or shrank at the same width: another period on it, an empty one.</summary>
    private void OnHeadSized(object sender, SizeChangedEventArgs e) => StageLighting.Reach(StageLight, Head);

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object sender, ScrollChangedEventArgs e) => StageShift.Y = -e.VerticalOffset;
}
