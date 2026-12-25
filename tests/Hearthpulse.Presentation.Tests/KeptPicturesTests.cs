using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Pages;
using Xunit.Abstractions;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Avalonia Battlegrounds page keeps its light, the strongest board, the rating line and the heroes' portraits as
/// pictures, so a scrolled page does not draw them again (docs/home-table.md, Cost): a picture is as sharp as what it
/// keeps, and what changes under it is seen.
/// </summary>
public sealed class KeptPicturesTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1, 1, 0)]
    [InlineData(1.5, 1, 0)]
    [InlineData(1, 1.2, 0.015)] // Between two pixels there; at nine tenths of its size 2.7 % of a picture differs.
    public void A_kept_picture_is_what_it_keeps(double screen, double scale, double most) => OnPage(scale, (window, page) =>
    {
        window.SetRenderScaling(screen);
        // A picture smooths its text in grey: the same without the picture, to compare the rest.
        TextOptions.SetTextRenderingMode(Chart(page), TextRenderingMode.Antialias);
        var kept = Capture(window);
        var holders = Holders(page);
        Assert.True(holders.Count >= 4, $"{holders.Count} pictures");
        var areas = holders.Select(h => new Rect(h.Bounds.Size).TransformToAABB(h.TransformToVisual(window)!.Value) * screen).ToList();
        var drawn = Drawn(window, holders);
        var width = (int)(window.Bounds.Width * screen);
        var (all, off) = (0, 0);
        for (var i = 0; i < kept.Length; i++)
        {
            // Not the light, the first: the page's text stands on it.
            if (areas.Skip(1).Any(a => a.Contains(new Point(i % width, i / width))))
            {
                (all, off) = (all + 1, off + (Far(kept[i], drawn[i], 40) ? 1 : 0));
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"screen {screen}, interface {scale}: {off} of {all} pixels differ"));
        Assert.InRange((double)off / all, 0, most);
    });

    [Fact]
    public void The_line_answers_the_pointer_and_the_theme() => OnPage(1, (window, page) =>
    {
        var calm = Line(window, page);
        Chart(page).HoverIndex = 2;
        Assert.NotEqual(calm, Line(window, page));
        Chart(page).HoverIndex = -1;
        Assert.Equal(calm, Line(window, page));

        var app = Application.Current!;
        try
        {
            Assert.True(ThemeEngine.Apply(app, ThemePalette.Resolve("Frost", 0, 0, 0)));
            ThemeEngine.Repaint(window);
            var frost = Capture(window);
            var drawn = Drawn(window, Holders(page));
            Assert.InRange(Enumerable.Range(0, frost.Length).Count(i => Far(frost[i], drawn[i], 60)), 0, frost.Length / 200);
        }
        finally
        {
            ThemeEngine.Apply(app, ThemePalette.Resolve(ThemePalette.DefaultName, 0, 0, 0));
        }
    });

    private static List<Panel> Holders(Visual page) => [.. page.GetVisualDescendants().OfType<Panel>().Where(p => p.CacheMode is BitmapCache)];

    /// <summary>The page without its pictures: Avalonia 12.1.4 lets go of one only when the view is taken off and put back.</summary>
    private static int[] Drawn(Window window, List<Panel> holders)
    {
        var view = window.Content;
        window.Content = null;
        holders.ForEach(p => p.CacheMode = null);
        window.Content = view;
        return Capture(window);
    }

    /// <summary>The line's own pixels: elsewhere in the window a theme transition of the sidebar may still be ending.</summary>
    private static int[] Line(Window window, Visual page)
    {
        var pixels = Capture(window);
        var chart = Chart(page);
        var area = new Rect(chart.Bounds.Size).TransformToAABB(chart.TransformToVisual(window)!.Value);
        var width = (int)window.Bounds.Width;
        return [.. pixels.Where((_, i) => area.Contains(new Point(i % width, i / width)))];
    }

    private static StatsLineChart Chart(Visual page) => page.GetVisualDescendants().OfType<StatsLineChart>().Single(c => c.Name == "RatingChart");

    private static void OnPage(double scale, Action<Window, BattlegroundsPage> check) => AvaloniaSkia.Run(() =>
        MainTourAvalonia.WithMain(Loc.English, new Size(1260, 1000), scale, (window, view, _) =>
        {
            view.ShowPage("Battlegrounds");
            MainTourAvalonia.Settle(window);
            var page = view.GetVisualDescendants().OfType<BattlegroundsPage>().Single();
            var chart = Chart(page);
            chart.Points = [.. Enumerable.Range(0, 40).Select(i => new Rating(6000 + 40 * i - i % 5 * 70))];
            chart.IsVisible = true;
            check(window, page);
        }));

    private static bool Far(int a, int b, int by) => Math.Abs((a & 0xFF) - (b & 0xFF)) > by || Math.Abs((a >> 8 & 0xFF) - (b >> 8 & 0xFF)) > by || Math.Abs((a >> 16 & 0xFF) - (b >> 16 & 0xFF)) > by;

    private sealed record Rating(double ChartValue) : IChartValue
    {
        public string ChartLabel => ChartValue.ToString("0", CultureInfo.InvariantCulture);
    }

    private static int[] Capture(Window window)
    {
        MainTourAvalonia.Settle(window);
        for (var frame = 0; frame < 4; frame++)
        {
            AvaloniaSkia.Draw();
        }

        using var picture = window.CaptureRenderedFrame()!;
        var pixels = new int[picture.PixelSize.Width * picture.PixelSize.Height];
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            picture.CopyPixels(new PixelRect(picture.PixelSize), handle.AddrOfPinnedObject(), pixels.Length * 4, picture.PixelSize.Width * 4);
            return pixels;
        }
        finally
        {
            handle.Free();
        }
    }
}
