using System.Windows;
using System.Windows.Media;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// The edge of a list's plate where End Turn breaks it in two (<see cref="CardList.BreakProperty"/>): each part is a plate of
/// its own, with all four corners and all four sides. Draws nothing while the plate is whole. Same as the Avalonia PlateBreak.
/// </summary>
public sealed class PlateBreak : FrameworkElement
{
    public PlateBreak() => IsHitTestVisible = false;

    /// <summary>The two plates of a panel <paramref name="size"/> large.</summary>
    internal static Rect[] Plates(Size size, RowHole at) =>
        [new(0, 0, size.Width, at.Top), new(0, at.Bottom, size.Width, Math.Max(0, size.Height - at.Bottom))];

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == CardList.BreakProperty)
        {
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        ArgumentNullException.ThrowIfNull(drawingContext);
        base.OnRender(drawingContext);
        if ((RowHole)GetValue(CardList.BreakProperty) is not { IsNone: false } at || TryFindResource("TierPlate") is not Brush brush)
        {
            return;
        }

        var pen = new Pen(brush, CardRowLayout.PlateEdge);
        pen.Freeze();
        const double inset = CardRowLayout.PlateEdge / 2, radius = CardRowLayout.PlateRadius - inset;
        foreach (var plate in Plates(RenderSize, at))
        {
            if (plate.Height > 2 * CardRowLayout.PlateRadius)
            {
                drawingContext.DrawRoundedRectangle(null, pen, Rect.Inflate(plate, -inset, -inset), radius, radius);
            }
        }
    }
}
