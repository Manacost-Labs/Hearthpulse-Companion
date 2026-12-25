#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// Where the counters' tokens go, the same in both overlays' <c>CounterWrap</c>. The player's stand in the table's bottom
/// left corner: rows of <see cref="Room"/>, the first at the bottom, so a new counter never moves the ones already there.
/// The opponent's stand beside their hero, one under another, their right ends on one line.
/// </summary>
public static class CounterFlow
{
    /// <summary>The width of a row: three short counters or two long ones, clear of the hand.</summary>
    public const double Room = 262;

    /// <summary>Between two tokens of a row, and between two rows.</summary>
    public const double Gap = 10;

    /// <inheritdoc cref="Gap"/>
    public const double RowGap = 8;

    /// <summary>The top left corner of each token, and the size they take together.</summary>
    /// <param name="sizes">The tokens' sizes in order.</param>
    /// <param name="rival">The opponent's column instead of the player's rows.</param>
    public static (IReadOnlyList<(double X, double Y)> Spots, double Width, double Height) Place(IReadOnlyList<(double Width, double Height)> sizes, bool rival)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        var spots = new (double X, double Y)[sizes.Count];
        double x = 0, y = 0, row = 0, width = 0;
        for (var i = 0; i < sizes.Count; i++)
        {
            var size = sizes[i];
            if (i > 0 && (rival || x + Gap + size.Width > Room))
            {
                y += row + RowGap;
                x = row = 0;
            }
            else if (i > 0)
            {
                x += Gap;
            }

            spots[i] = (x, y);
            x += size.Width;
            row = Math.Max(row, size.Height);
            width = Math.Max(width, x);
        }

        var height = y + row;
        for (var i = 0; i < spots.Length; i++)
        {
            spots[i] = rival ? (width - sizes[i].Width, spots[i].Y) : (spots[i].X, height - spots[i].Y - sizes[i].Height);
        }

        return (spots, width, height);
    }
}
