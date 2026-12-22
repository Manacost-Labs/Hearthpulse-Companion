#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Controls;
#else
namespace Hearthpulse.UI.Controls;
#endif

/// <summary>
/// Where a one-element strip (<c>BoardStrip</c>, <c>CardStrip</c>) puts its items: <see cref="Count"/> of one size in a
/// row, <see cref="Gap"/> apart (below zero they overlap), after <see cref="Lead"/> of room for what hangs over the first
/// one's left edge. A row with less room than <see cref="Width"/> is drawn smaller, never cut.
/// </summary>
public readonly record struct StripLayout(int Count, double ItemWidth, double Gap, double Lead = 0)
{
    /// <summary>How far the item under the pointer or the focus stands above the others.</summary>
    public const double Lift = 4;

    private double Step => ItemWidth + Gap;

    public double Width => Count <= 0 ? 0 : Lead + (Count * ItemWidth) + ((Count - 1) * Gap);

    /// <summary>1 while the row fits <paramref name="room"/> (infinite: always), else how much smaller it is drawn.</summary>
    public double ScaleIn(double room) => Width <= 0 || room >= Width ? 1 : Math.Max(0, room / Width);

    /// <summary>The left edge of item <paramref name="index"/> at <paramref name="scale"/>.</summary>
    public double LeftOf(int index, double scale) => (Lead + (index * Step)) * scale;

    /// <summary>The item under <paramref name="x"/> at <paramref name="scale"/>; -1 beside the row and in a gap.</summary>
    public int IndexAt(double x, double scale)
    {
        if (Count <= 0 || scale <= 0 || Step <= 0)
        {
            return -1;
        }

        var at = (x / scale) - Lead;
        var index = (int)Math.Floor(at / Step);
        return index == Count && at < Width - Lead ? Count - 1
            : index < 0 || index >= Count || at - (index * Step) > ItemWidth ? -1
            : index;
    }
}
