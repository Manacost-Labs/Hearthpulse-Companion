using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Hearthpulse.UI.Main;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// The theme gallery of Settings, Appearance: as many columns as keep a tile <see cref="ThemeChoice.GalleryTileMinWidth"/>
/// wide (with its gap), the columns sharing the whole width, every row as tall as its tallest tile. The count comes from the
/// width the panel is measured with, so it cannot lag behind the layout (r13: a SizeChanged handler on the ItemsControl left
/// a UniformGrid with all the tiles in one row).
/// </summary>
public sealed class GalleryPanel : Panel
{
    private int _columns = 1;

    protected override Size MeasureOverride(Size availableSize)
    {
        var tiles = Shown();
        _columns = double.IsInfinity(availableSize.Width) ? Math.Max(tiles.Count, 1) : ThemeChoice.GalleryColumns(availableSize.Width);
        var cell = double.IsInfinity(availableSize.Width)
            ? ThemeChoice.GalleryTileMinWidth + ThemeChoice.GalleryTileGap
            : availableSize.Width / _columns;
        var height = 0.0;
        for (var start = 0; start < tiles.Count; start += _columns)
        {
            var tallest = 0.0;
            for (var i = start; i < Math.Min(start + _columns, tiles.Count); i++)
            {
                tiles[i].Measure(new Size(cell, double.PositiveInfinity));
                tallest = Math.Max(tallest, tiles[i].DesiredSize.Height);
            }

            height += tallest;
        }

        return new Size(double.IsInfinity(availableSize.Width) ? cell * Math.Min(_columns, tiles.Count) : availableSize.Width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var tiles = Shown();
        var columns = ThemeChoice.GalleryColumns(finalSize.Width);
        var scale = LayoutHelper.GetLayoutScale(this);
        var top = 0.0;
        for (var start = 0; start < tiles.Count; start += columns)
        {
            var end = Math.Min(start + columns, tiles.Count);
            var tallest = 0.0;
            for (var i = start; i < end; i++)
            {
                tallest = Math.Max(tallest, tiles[i].DesiredSize.Height);
            }

            // A short last row keeps the column width (like the WPF UniformGrid), it does not stretch its tiles
            for (var i = start; i < end; i++)
            {
                var left = Edge(i - start, columns, finalSize.Width, scale);
                var right = Edge(i - start + 1, columns, finalSize.Width, scale);
                tiles[i].Arrange(new Rect(left, top, right - left, tallest));
            }

            top += tallest;
        }

        return finalSize;
    }

    // Tiles end on whole device pixels, each where the next begins: a fractional one (929 / 4) ran past the right edge.
    private static double Edge(int index, int count, double width, double scale) =>
        index >= count ? width : Math.Round(index * width / count * scale) / scale;

    private List<Control> Shown() => Children.Where(c => c.IsVisible).ToList();
}
