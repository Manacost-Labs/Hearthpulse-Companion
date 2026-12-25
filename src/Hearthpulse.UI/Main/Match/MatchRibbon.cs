using Avalonia;
using Avalonia.Controls;

namespace Hearthpulse.UI.Main.Match;

/// <summary>The panel of the turns under the match page's table (<see cref="MatchRibbonLayout"/>). Same as the WPF MatchRibbon.</summary>
public sealed class MatchRibbon : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        var (perRow, width) = MatchRibbonLayout.Fit(Children.Count, availableSize.Width);
        var height = 0.0;
        foreach (Control child in Children)
        {
            child.Measure(new Size(width, double.PositiveInfinity));
            height = Math.Max(height, child.DesiredSize.Height);
        }

        return new Size(Math.Min(Children.Count, perRow) * width, Rows(perRow) * height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (perRow, width) = MatchRibbonLayout.Fit(Children.Count, finalSize.Width);
        var height = finalSize.Height / Math.Max(1, Rows(perRow));
        for (var i = 0; i < Children.Count; i++)
        {
            Children[i].Arrange(new Rect(i % perRow * width, i / perRow * height, width, height));
        }

        return finalSize;
    }

    private int Rows(int perRow) => (Children.Count + perRow - 1) / perRow;
}
