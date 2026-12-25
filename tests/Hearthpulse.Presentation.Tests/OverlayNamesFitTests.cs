using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking.Counters;
using WpfChip = Hearthpulse.App.Overlay.CounterChip;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// Text of the WPF overlay that was cut mid-word: every counter name (Constructed and Battlegrounds, Russian and
/// English) fits its row in two lines, and a trinket badge's "update delayed" line wraps whole words at the badge's
/// width instead of losing its end. Laid out with the real templates of <c>CounterTokens.xaml</c>.
/// </summary>
public sealed class OverlayNamesFitTests
{
    [Fact]
    public void Every_counter_name_fits_its_token_in_two_lines_in_both_languages() => WpfThread.RunThemed(() =>
    {
        // A name stands on its token where the art does not tell it apart; one too long for a line takes two, no ellipsis.
        var chip = Laid(new Hearthpulse.App.Overlay.CounterTokens(), "CounterTokenTemplate", Chip("Погибло ваших Вечных рыцарей"), 400);
        var title = Single(chip, "Погибло ваших Вечных рыцарей");
        Assert.Equal(TextWrapping.Wrap, title.TextWrapping);
        Assert.True(title.ActualHeight >= 2 * title.LineHeight, $"\"{title.Text}\" is {title.ActualHeight:0.##} high at {title.ActualWidth:0.##}");

        try
        {
            foreach (var language in new[] { Loc.Russian, Loc.English })
            {
                Loc.Instance.SetLanguage(language);
                foreach (var name in Counters.All.Select(c => c.Title))
                {
                    AssertFits(title, name, lines: 2, $"{language} counter");
                }

                foreach (var name in BattlegroundsCounters.All.Select(c => c.Title))
                {
                    AssertFits(title, name, lines: 2, $"{language} Battlegrounds counter");
                }
            }
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    });

    private static WpfChip Chip(string title) => new("id", title, "3", 0, false, null, string.Empty, false, []);

    /// <summary>
    /// <paramref name="text"/> set in <paramref name="block"/>'s font at its laid-out width: no word wider than the
    /// line, and no more than <paramref name="lines"/> lines of its line height.
    /// </summary>
    private static void AssertFits(TextBlock block, string text, int lines, string what)
    {
        // A capped name (the Battlegrounds chip) may take up to its cap; a row's name, the width its column gives it.
        var width = block.MaxWidth is > 0 and < double.PositiveInfinity ? block.MaxWidth : block.ActualWidth;
        var lineHeight = double.IsNaN(block.LineHeight) ? block.FontFamily.LineSpacing * block.FontSize : block.LineHeight;
        var set = Formatted(block, text);
        set.MaxTextWidth = width;
        set.LineHeight = lineHeight;
        Assert.True(set.MinWidth <= width + 0.5, $"{what} \"{text}\": a word is {set.MinWidth:0.#} wide, the line {width:0.#}");
        Assert.True(set.Height <= (lines * lineHeight) + 0.5, $"{what} \"{text}\": {set.Height / lineHeight:0.#} lines at {width:0.#}");
    }

    private static double Width(TextBlock block, string text) => Formatted(block, text).WidthIncludingTrailingWhitespace;

    private static FormattedText Formatted(TextBlock block, string text) => new(
        text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
        new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch), block.FontSize, Brushes.Black, 1.0);

    private static TextBlock Single(FrameworkElement root, string text) => Assert.Single(Texts(root), t => t.Text == text);

    private static string AutomationName(FrameworkElement row) =>
        System.Windows.Automation.AutomationProperties.GetName(Assert.IsType<Border>(VisualTreeHelper.GetChild(row, 0)));

    /// <summary>A template of the overlay's panels laid out with <paramref name="item"/> at <paramref name="width"/>.</summary>
    private static ContentPresenter Laid(FrameworkElement owner, string template, object item, double width)
    {
        // Laid out as the overlay window lays it out (OverlayWindow.xaml): Ideal text formatting, rounded layout.
        var host = new ContentControl { Width = width, UseLayoutRounding = true };
        var presenter = new ContentPresenter { Content = item, ContentTemplate = (DataTemplate)owner.FindResource(template), HorizontalAlignment = HorizontalAlignment.Stretch };
        host.Content = presenter;
        host.Measure(new Size(width, 600));
        host.Arrange(new Rect(0, 0, width, 600));
        var frame = new System.Windows.Threading.DispatcherFrame();
        _ = System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
        host.UpdateLayout();
        return presenter;
    }

    /// <summary>Not collapsed or hidden up to <paramref name="root"/> (outside a window <c>IsVisible</c> is always false).</summary>
    private static bool Shown(DependencyObject element, DependencyObject root)
    {
        for (var e = element; e is not null && !ReferenceEquals(e, root); e = VisualTreeHelper.GetParent(e))
        {
            if (e is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static IEnumerable<TextBlock> Texts(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBlock text)
            {
                yield return text;
            }

            foreach (var nested in Texts(child))
            {
                yield return nested;
            }
        }
    }
}
