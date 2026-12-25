using System.Windows;
using System.Windows.Controls;

namespace Hearthpulse.App.Main.Match;

/// <summary>The panel of the turns under the match page's table (<see cref="MatchRibbonLayout"/>). Same as the Avalonia MatchRibbon.</summary>
public sealed class MatchRibbon : Panel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        var (perRow, width) = MatchRibbonLayout.Fit(InternalChildren.Count, availableSize.Width);
        var height = 0.0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(width, double.PositiveInfinity));
            height = Math.Max(height, child.DesiredSize.Height);
        }

        return new Size(Math.Min(InternalChildren.Count, perRow) * width, Rows(perRow) * height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var (perRow, width) = MatchRibbonLayout.Fit(InternalChildren.Count, finalSize.Width);
        var height = finalSize.Height / Math.Max(1, Rows(perRow));
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            InternalChildren[i].Arrange(new Rect(i % perRow * width, i / perRow * height, width, height));
        }

        return finalSize;
    }

    private int Rows(int perRow) => (InternalChildren.Count + perRow - 1) / perRow;
}
