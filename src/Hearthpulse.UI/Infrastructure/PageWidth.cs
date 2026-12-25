using Avalonia.Controls;

namespace Hearthpulse.UI.Infrastructure;

/// <summary>
/// How much room a page of table rows has (Home, History): classes on its grid (<c>Grid.home</c>), which the styles of
/// GameRowStyles.axaml read. In WPF an inherited property.
/// </summary>
public static class PageWidth
{
    /// <summary>The page is narrow under this width: smaller tables and tokens, the time in a row's caption.</summary>
    public const double Narrow = 950;

    /// <summary>Under this a row's table takes a line of its own (the compact window).</summary>
    public const double Small = 720;

    /// <summary>From this width a page has room for a column beside its table (the match page's events).</summary>
    public const double Wide = 1240;

    /// <summary>Marks <paramref name="page"/> for its <paramref name="width"/>; the margin on its two sides.</summary>
    public static double Fit(Grid page, double width)
    {
        page.Classes.Set("homeNarrow", width < Narrow);
        page.Classes.Set("homeSmall", width < Small);
        page.Classes.Set("homeWide", width >= Wide);
        return width < Small ? 16 : width < Narrow ? 24 : 40;
    }
}
