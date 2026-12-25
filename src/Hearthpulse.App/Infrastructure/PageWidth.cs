using System.Windows;

namespace Hearthpulse.App.Infrastructure;

/// <summary>
/// How much room a page of table rows has (Home, History), inherited by everything on it: a row's own binding to its page
/// would look for it up the tree, seven times a row. In Avalonia the page's grid carries classes instead.
/// </summary>
public static class PageWidth
{
    /// <summary>The page is narrow under this width: smaller tables and tokens, the time in a row's caption.</summary>
    public const double Narrow = 950;

    /// <summary>Under this a row's table takes a line of its own (the smallest window at 120 %).</summary>
    public const double Small = 720;

    /// <summary>From this width a page has room for a column beside its table (the match page's events).</summary>
    public const double Wide = 1240;

    public static readonly DependencyProperty IsNarrowProperty = DependencyProperty.RegisterAttached(
        "IsNarrow", typeof(bool), typeof(PageWidth), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static readonly DependencyProperty IsSmallProperty = DependencyProperty.RegisterAttached(
        "IsSmall", typeof(bool), typeof(PageWidth), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static readonly DependencyProperty IsWideProperty = DependencyProperty.RegisterAttached(
        "IsWide", typeof(bool), typeof(PageWidth), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static bool GetIsNarrow(DependencyObject element) => (bool)element.GetValue(IsNarrowProperty);

    public static void SetIsNarrow(DependencyObject element, bool value) => element.SetValue(IsNarrowProperty, value);

    public static bool GetIsSmall(DependencyObject element) => (bool)element.GetValue(IsSmallProperty);

    public static void SetIsSmall(DependencyObject element, bool value) => element.SetValue(IsSmallProperty, value);

    public static bool GetIsWide(DependencyObject element) => (bool)element.GetValue(IsWideProperty);

    public static void SetIsWide(DependencyObject element, bool value) => element.SetValue(IsWideProperty, value);

    /// <summary>Marks <paramref name="page"/> for its <paramref name="width"/>; the margin on its two sides.</summary>
    public static double Fit(DependencyObject page, double width)
    {
        SetIsNarrow(page, width < Narrow);
        SetIsSmall(page, width < Small);
        SetIsWide(page, width >= Wide);
        return width < Small ? 16 : width < Narrow ? 24 : 40;
    }
}
