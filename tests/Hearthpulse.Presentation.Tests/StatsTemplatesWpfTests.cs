using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Main;
using Hearthpulse.App.Main.Stats;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core.Battlegrounds;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The WPF twins of the headless cases in StatsTemplatesTests (TASK-2026-12-05-main-window-banner, P3), built with the
/// theme: a KPI tile is the KpiTile plate with no 2-px gold rule under its label, and a place nobody finished on shows
/// its empty track, its place and a "—" in Muted, whole and with its tip.
/// </summary>
public sealed class StatsTemplatesWpfTests
{
    [Fact]
    public void Wpf_kpi_tile_has_no_rule_and_an_empty_place_keeps_its_track() => WpfThread.RunThemed(() =>
    {
        var view = new BattlegroundsStatsView();
        var tiles = new ItemsControl
        {
            ItemsSource = new[] { new StatTile("Highest MMR", "1 180", "+214 this period", 1) },
            ItemTemplate = (DataTemplate)view.FindResource("StatsTile"),
        };
        var places = new ItemsControl
        {
            ItemsSource = new[] { new BgPlaceRow("1st", "50 %", 1, true, "tip one"), new BgPlaceRow("5th", "0 %", 0, false, "tip five") },
            ItemTemplate = (DataTemplate)view.FindResource("BgPlaceRowTemplate"),
        };
        var host = new StackPanel { Width = 600, Children = { tiles, places } };
        host.Measure(new Size(600, 800));
        host.Arrange(new Rect(0, 0, 600, 800));
        host.UpdateLayout();

        var plate = Descendants<Border>(tiles).First(b => b.DataContext is StatTile);
        Assert.Same(Application.Current.FindResource("KpiTile"), plate.Style);
        Assert.DoesNotContain(Descendants<Border>(plate), b => b.Height == 2);
        // Graphite: a KPI tile is a cell of the flat strip, on the card fill (was the raised Surface2)
        Assert.Equal(Color(Application.Current.FindResource("CardFill")), Color(plate.Background));

        var muted = Color(Application.Current.FindResource("Muted"));
        var rows = Descendants<Grid>(places).Where(g => g.DataContext is BgPlaceRow && VisualTreeHelper.GetParent(g) is ContentPresenter).ToList();
        Assert.Equal(2, rows.Count);
        var empty = rows.Single(g => ((BgPlaceRow)g.DataContext).Empty);
        Assert.Equal(1, empty.Opacity);
        Assert.Equal("tip five", empty.ToolTip);
        var bar = Descendants<ProgressBar>(empty).Single();
        Assert.Equal(Visibility.Visible, bar.Visibility);
        Assert.True(bar.ActualWidth > 100, $"track {bar.ActualWidth}");
        Assert.Equal(Color(Application.Current.FindResource("Surface4")), Color(bar.Background));

        var shown = Descendants<TextBlock>(empty).Where(t => t.Visibility == Visibility.Visible).ToList();
        Assert.Equal(["5th", "—"], shown.Select(t => t.Text));
        Assert.All(shown, t => Assert.Equal(muted, Color(t.Foreground)));

        var full = rows.Single(g => !((BgPlaceRow)g.DataContext).Empty);
        var fullShown = Descendants<TextBlock>(full).Where(t => t.Visibility == Visibility.Visible).ToList();
        Assert.Equal(["1st", "50 %"], fullShown.Select(t => t.Text));
        Assert.NotEqual(muted, Color(fullShown[0].Foreground));
    });

    [Fact]
    public void Wpf_bg_hover_card_draws_seven_minion_tokens_and_fits_narrow_chart() => WpfThread.RunThemed(() =>
    {
        var view = new BattlegroundsStatsView();
        var template = (DataTemplate)view.FindResource("BgHoverCard");
        var board = Enumerable.Range(1, 7)
            .Select(i => new BoardMinionRow($"BG21_00{i}", $"Minion {i}", i * 10, i * 12, i % 2 == 0)
            {
                Face = new MinionFace($"BG21_00{i}", i * 10, i * 12, i % 2 == 0) { BaseAttack = 2, BaseHealth = 3 },
            })
            .ToList();
        var point = new BgGamePoint(7000, "7,000", "BG_HERO_01", "Hero", "1st", "Win", "+98", 98, "Today", board);
        var chart = new StatsLineChart
        {
            Width = 352,
            Height = 250,
            Axis = ChartAxis.Number,
            HoverTemplate = template,
            Points = [point],
            HoverIndex = 0,
        };
        view.Content = chart;
        view.Measure(new Size(352, 250));
        view.Arrange(new Rect(0, 0, 352, 250));
        view.UpdateLayout();

        var presenter = Descendants<ContentPresenter>(chart).Single(p => p.Content is BgGamePoint);
        Assert.True(presenter.ActualWidth <= 352.1, $"hover card {presenter.ActualWidth}");

        var tokens = Descendants<MinionToken>(presenter).ToList();
        Assert.Equal(7, tokens.Count);
        Assert.Equal(board.Select(b => b.Face), tokens.Select(t => t.Face));

        var cells = Descendants<Grid>(presenter).Where(g => g.DataContext is BoardMinionRow).ToList();
        Assert.Equal(7, cells.Count);
        Assert.All(cells, c => Assert.Equal(((BoardMinionRow)c.DataContext).Tip, c.ToolTip));

        chart.Width = 570;
        view.Measure(new Size(570, 250));
        view.Arrange(new Rect(0, 0, 570, 250));
        view.UpdateLayout();
        Assert.Equal(474, presenter.ActualWidth, 0.5);
    });

    private static Color? Color(object? brush) => (brush as SolidColorBrush)?.Color;

    private static IEnumerable<T> Descendants<T>(DependencyObject node) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = VisualTreeHelper.GetChild(node, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var deeper in Descendants<T>(child))
            {
                yield return deeper;
            }
        }
    }
}
