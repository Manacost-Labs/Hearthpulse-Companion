#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Controls;
#else
namespace Hearthpulse.UI.Controls;
#endif

/// <summary>
/// Where a page banner's actions go and how wide its text column is, the same in both apps: the actions keep their
/// whole width at the top right and the text column gives way to them, down to <see cref="MinText"/>; past that, and
/// always when the banner is narrow, the actions go under the subtitle and the text column is its full share again. A
/// toolbar of five labelled buttons (the match page) no longer runs off the banner's edge.
/// </summary>
public static class PageBannerLayout
{
    /// <summary>The narrowest the text column gets beside the actions (a two-word title and the match's ‹ 1 of 14 › row).</summary>
    public const double MinText = 320;

    /// <summary>The gap between the text column and the actions beside it.</summary>
    public const double Gap = 8;

    /// <summary>
    /// The text column's width and whether the actions go under the subtitle. <paramref name="room"/> is the column's
    /// share up to the art box, <paramref name="body"/> the banner's width inside its padding, <paramref name="actions"/>
    /// the actions' own width without their margin (0 for none). Whole pixels down, so rounding never eats the gap.
    /// </summary>
    public static (double Text, bool Below) Fit(double room, double body, double actions, bool narrow)
    {
        room = Math.Max(0, Math.Floor(room));
        if (narrow)
        {
            return (room, true);
        }

        if (actions <= 0)
        {
            return (room, false);
        }

        var beside = Math.Floor(body - actions - Gap);
        return beside >= room ? (room, false)
            : beside >= MinText ? (beside, false)
            : (room, true);
    }
}
