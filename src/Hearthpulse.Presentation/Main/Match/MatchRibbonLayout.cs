#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>
/// The turns under the match page's table (<c>MatchRibbon</c>) in both UIs: one row while every turn has
/// <see cref="Least"/>, then rows of equal length, so a long game leaves no lone turn on the last one.
/// </summary>
internal static class MatchRibbonLayout
{
    /// <summary>A turn's width with room to spare: its portrait and the space round it.</summary>
    public const double Most = 58;

    /// <summary>A turn's least width: its portrait almost touches the next.</summary>
    public const double Least = 40;

    /// <summary>How many turns a row takes in <paramref name="room"/>, and how wide each is.</summary>
    public static (int PerRow, double Width) Fit(int count, double room)
    {
        if (count <= 0 || double.IsInfinity(room))
        {
            return (Math.Max(1, count), Most);
        }

        var most = Math.Max(1, (int)(room / Least));
        var rows = (count + most - 1) / most;
        var perRow = (count + rows - 1) / rows;
        return (perRow, Math.Min(Most, Math.Floor(room / perRow)));
    }
}
