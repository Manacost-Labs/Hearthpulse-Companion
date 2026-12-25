using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Desktop;

/// <summary>Render-check scenes of the My Stats pages: each page in a tall window and the chart hover cards.</summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderMyStatsAsync(Window main, MainView view, AppHost host, string folder)
    {
        // The Arena page's runs with the finished one's rewards, whatever ran before in this data copy (as WPF does).
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HEARTHPULSE_DATA")))
        {
            ArenaRunsScene.AddTo(host.History);
            await host.Main.RefreshAsync();
        }

        // A tall window shows a page's whole stats. The
        // Arena page is shot whole, as WPF shoots it: the window grows to its content (1300 cut its last class row).
        foreach (var (page, height) in new[] { ("Battlegrounds", 1900), ("Constructed", 2000), ("Arena", 1300) })
        {
            main.Height = height;
            view.ShowPage(page);
            if (page == "Arena")
            {
                await GrowToPageAsync(main, view);
            }

            await Save(main, Path.Combine(folder, $"main-{page.ToLowerInvariant()}-full.png"));
        }

        main.Height = 840;
        var bgPoints = host.Main.BgRatingChart;
        if (bgPoints.Count > 0)
        {
            view.ShowPage("Battlegrounds");
            var index = bgPoints.Select((p, i) => (Point: (BgGamePoint)p, Index: i))
                .Where(x => x.Point.Board.Count > 0)
                .Select(x => x.Index)
                .DefaultIfEmpty(bgPoints.Count - 1)
                .Last();
            view.HoverBattlegroundsGame(index);
            await Save(main, Path.Combine(folder, "main-battlegrounds-hover.png"));

            // The same card with a late game's board: five-digit stats and a 40-letter hero name, which must not run together.
            if (view.GetVisualDescendants().OfType<StatsLineChart>().FirstOrDefault(c => c.Name == "RatingChart") is { } chart)
            {
                var wide = bgPoints.ToList();
                wide[index] = WideBoardSample.Apply((BgGamePoint)wide[index], host.Cards);
                chart.SetCurrentValue(StatsLineChart.PointsProperty, wide);
                view.HoverBattlegroundsGame(index);
                await Save(main, Path.Combine(folder, "main-battlegrounds-hover-wide.png"));
                main.Width = 1040;
                await Save(main, Path.Combine(folder, "main-battlegrounds-hover-1040.png"));
                main.Width = 1260;
                chart.SetCurrentValue(StatsLineChart.PointsProperty, bgPoints);
            }

            view.HoverBattlegroundsGame(-1);
        }

        var ctPoints = host.Main.CtRankChart;
        if (ctPoints.Count > 0)
        {
            view.ShowPage("Constructed");
            view.HoverConstructedGame(ctPoints.Count / 2);
            await Save(main, Path.Combine(folder, "main-constructed-hover.png"));
            view.HoverConstructedGame(-1);
        }

        // Phone-sized pages: filters under the titles, stacked cards, the hero table without its charts.
        main.Width = 420;
        foreach (var (page, height) in new[] { ("Battlegrounds", 2600), ("Constructed", 3000), ("Arena", 2200) })
        {
            main.Height = height;
            view.ShowPage(page);
            await Save(main, Path.Combine(folder, $"main-{page.ToLowerInvariant()}-compact.png"));
        }

        main.Width = 1260;
        main.Height = 840;
    }

    /// <summary>
    /// The Battlegrounds page at HEARTHPULSE_RENDER_WIDTH: the window, the whole page, the heroes with every column, the hover
    /// plate of a game on its lane.
    /// </summary>
    private static async Task RenderBattlegroundsAsync(Window main, MainView view, AppHost host, string folder)
    {
        main.Width = RenderWidth ?? main.Width;
        view.ShowPage("Battlegrounds");
        await Save(main, Path.Combine(folder, "main-battlegrounds.png"));
        var height = main.Height;
        main.Height = 2400;
        await Save(main, Path.Combine(folder, "main-battlegrounds-full.png"));
        host.Main.BgHeroAllColumns = true;
        await Save(main, Path.Combine(folder, "main-battlegrounds-columns.png"));
        host.Main.BgHeroAllColumns = false;
        main.Height = height;
        if (view.GetVisualDescendants().OfType<PlaceLane>().FirstOrDefault(l => l is { IsEffectivelyVisible: true, Place.Empty: false }) is { } lane)
        {
            lane.BringIntoView();
            await Task.Delay(500);
            lane.Hover(0);
            await Save(main, Path.Combine(folder, "main-battlegrounds-lane.png"));
            lane.Hover(-1);
        }
    }

    /// <summary>Makes the window tall enough that the shown page's scroller has nothing left below its viewport.</summary>
    private static async Task GrowToPageAsync(Window main, MainView view)
    {
        for (var pass = 0; pass < 3; pass++)
        {
            await Task.Delay(500);
            Dispatcher.UIThread.RunJobs();
            var page = view.GetVisualDescendants().OfType<ScrollViewer>()
                .Where(s => (s.Classes.Contains("page") || s.Name == "Scroller") && s.IsEffectivelyVisible && s.Viewport.Height > 0)
                .OrderByDescending(s => s.Extent.Height)
                .FirstOrDefault();
            var missing = page is null ? 0 : page.Extent.Height - page.Viewport.Height;
            if (missing <= 1)
            {
                return;
            }

            main.Height += Math.Ceiling(missing) + 24;
        }
    }
}

/// <summary>A late game's final board for the rating chart's hover card: stats from three to five digits, a long hero name.</summary>
internal static class WideBoardSample
{
    public static BgGamePoint Apply(BgGamePoint point, CardDb cards) => point with
    {
        HeroName = Loc.Instance.Language == Loc.Russian
            ? "Ноздорму на курорте в бухте Злачной Тени"
            : "Nozdormu on vacation at the Gilded Cove!",
        Board = [.. new[]
            {
                (186, 195, FaceMarks.Taunt | FaceMarks.DivineShield),
                (373, 138, FaceMarks.Windfury),
                (955, 955, FaceMarks.Reborn),
                (1240, 1300, FaceMarks.Poisonous),
                (12_500, 9800, FaceMarks.Stealth),
                (9999, 10_000, FaceMarks.Venomous),
                (99_960, 7, FaceMarks.MegaWindfury),
            }
            .Select((s, i) =>
            {
                var id = point.Board.Count > 0 ? point.Board[i % point.Board.Count].CardId : "BG21_001";
                var name = point.Board.Count > 0 ? point.Board[i % point.Board.Count].Name : "Minion";
                var golden = i % 3 == 0;
                return new BoardMinionRow(id, name, s.Item1, s.Item2, golden)
                {
                    Face = MinionFaces.Build(cards, id, s.Item1, s.Item2, golden, s.Item3),
                };
            })],
    };
}
