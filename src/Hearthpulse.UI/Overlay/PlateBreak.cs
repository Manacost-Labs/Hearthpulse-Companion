using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// The edge of a list's plate where End Turn breaks it in two (<see cref="CardList.BreakProperty"/>): each part is a plate of
/// its own, with all four corners and all four sides. Draws nothing while the plate is whole. Same as the WPF PlateBreak.
/// </summary>
public sealed class PlateBreak : Control
{
    static PlateBreak()
    {
        AffectsRender<PlateBreak>(CardList.BreakProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<PlateBreak>(false);
    }

    /// <summary>The two plates of a panel <paramref name="size"/> large.</summary>
    internal static Rect[] Plates(Size size, RowHole at) =>
        [new(0, 0, size.Width, at.Top), new(0, at.Bottom, size.Width, Math.Max(0, size.Height - at.Bottom))];

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (GetValue(CardList.BreakProperty) is not { IsNone: false } at || !this.TryFindResource("TierPlate", ActualThemeVariant, out var found) || found is not IBrush brush)
        {
            return;
        }

        var pen = new ImmutablePen(brush.ToImmutable(), CardRowLayout.PlateEdge);
        foreach (var plate in Plates(Bounds.Size, at))
        {
            if (plate.Height > 2 * CardRowLayout.PlateRadius)
            {
                context.DrawRectangle(null, pen, plate.Deflate(CardRowLayout.PlateEdge / 2),
                    CardRowLayout.PlateRadius - (CardRowLayout.PlateEdge / 2), CardRowLayout.PlateRadius - (CardRowLayout.PlateEdge / 2));
            }
        }
    }
}
