#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Controls;
#else
namespace Hearthpulse.UI.Controls;
#endif

/// <summary>The points of a <c>TrendLine</c>: evenly across the width, the lowest value at the bottom and the highest at the top.</summary>
public static class TrendGeometry
{
    public const double Stroke = 2;

    /// <summary>The last point's radius; the line keeps this far from every edge.</summary>
    public const double Dot = 4;

    /// <summary>A line wider than this says no more: it takes the room it gets up to here.</summary>
    public const double Widest = 240;

    public static IReadOnlyList<(double X, double Y)> Of(IReadOnlyList<double> values, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count < 2 || width <= 2 * Dot || height <= 2 * Dot)
        {
            return [];
        }

        var (low, high) = (values.Min(), values.Max());
        var step = (width - (2 * Dot)) / (values.Count - 1);
        return values.Select((v, i) => (
            Dot + (i * step),
            high > low ? Dot + ((high - v) / (high - low) * (height - (2 * Dot))) : height / 2)).ToList();
    }
}
