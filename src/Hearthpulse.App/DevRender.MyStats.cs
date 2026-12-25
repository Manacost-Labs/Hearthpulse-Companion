using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearthpulse.App.Main;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.App;

/// <summary>Render-check scenes of the My Stats pages: each page at full length and the chart hover cards.</summary>
public partial class App
{
    private async Task RenderMyStatsAsync(string folder)
    {
        // The Arena page's runs with the finished one's rewards, whatever ran before in this data copy (as Avalonia does).
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("HEARTHPULSE_DATA")))
        {
            ArenaRunsScene.AddTo(_history);
            await _mainViewModel.RefreshAsync();
        }

        foreach (var page in new[] { "Battlegrounds", "Constructed", "Arena" })
        {
            _main.ShowPage(page);
            await Task.Delay(2500);
            _main.UpdateLayout();
            if (page == "Battlegrounds")
            {
                SaveBattlegrounds(folder, "main-battlegrounds-full.png");
            }
            else if (page == "Constructed")
            {
                SaveConstructed(folder, "main-constructed-full.png");
            }
            else
            {
                SaveArena(folder, "main-arena-full.png");
            }
        }

        // Hover cards: the latest game that saved a final board (Battlegrounds), a ranked game mid-chart (Constructed).
        _main.ShowPage("Battlegrounds");
        var bgPoints = _mainViewModel.BgRatingChart;
        if (bgPoints.Count > 0)
        {
            var index = bgPoints.Select((p, i) => (Point: (BgGamePoint)p, Index: i))
                .Where(x => x.Point.Board.Count > 0)
                .Select(x => x.Index)
                .DefaultIfEmpty(bgPoints.Count - 1)
                .Last();
            _main.PageBattlegrounds.BgStats.HoverGame(index);
            await Task.Delay(2500);
            _main.UpdateLayout();
            Save(_main, Path.Combine(folder, "main-battlegrounds-hover.png"));

            // The same card with a late game's board: five-digit stats and a 40-letter hero name, which must not run together.
            var chart = _main.PageBattlegrounds.BgStats.RatingChart;
            var wide = bgPoints.ToList();
            wide[index] = WideBoardSample.Apply((BgGamePoint)wide[index], _cards);
            chart.SetCurrentValue(Controls.StatsLineChart.PointsProperty, wide);
            _main.PageBattlegrounds.BgStats.HoverGame(index);
            await Task.Delay(1500);
            _main.UpdateLayout();
            Save(_main, Path.Combine(folder, "main-battlegrounds-hover-wide.png"));
            var width = _main.Width;
            _main.Width = 1040;
            await Task.Delay(500);
            _main.UpdateLayout();
            Save(_main, Path.Combine(folder, "main-battlegrounds-hover-1040.png"));
            _main.Width = width;
            chart.SetCurrentValue(Controls.StatsLineChart.PointsProperty, bgPoints);
            _main.PageBattlegrounds.BgStats.HoverGame(-1);
        }

        _main.ShowPage("Constructed");
        var ctPoints = _mainViewModel.CtRankChart;
        if (ctPoints.Count > 0)
        {
            _main.PageConstructed.CtStats.HoverGame(ctPoints.Count / 2);
            await Task.Delay(2500);
            _main.UpdateLayout();
            Save(_main, Path.Combine(folder, "main-constructed-hover.png"));
            _main.PageConstructed.CtStats.HoverGame(-1);
        }
    }

    /// <summary>
    /// The Battlegrounds page at HEARTHPULSE_RENDER_WIDTH: the window, the whole page, the heroes with every column, the hover
    /// plate of a game on its lane.
    /// </summary>
    private async Task RenderBattlegroundsAsync(string folder)
    {
        _main.Width = RenderWidth ?? _main.Width;
        _main.ShowPage("Battlegrounds");
        await Task.Delay(3000);
        _main.UpdateLayout();
        Save(_main, Path.Combine(folder, "main-battlegrounds.png"));
        SaveBattlegrounds(folder, "main-battlegrounds-full.png");
        _mainViewModel.BgHeroAllColumns = true;
        await Task.Delay(1500);
        SaveBattlegrounds(folder, "main-battlegrounds-columns.png");
        _mainViewModel.BgHeroAllColumns = false;
        if (Lane(_main.PageBattlegrounds) is { } lane)
        {
            lane.BringIntoView();
            await Task.Delay(500);
            lane.Hover(0);
            await Task.Delay(1000);
            Save(_main, Path.Combine(folder, "main-battlegrounds-lane.png"));
            lane.Hover(-1);
        }
    }

    /// <summary>The first lane with a game on it.</summary>
    private static Controls.PlaceLane? Lane(DependencyObject under)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(under); i++)
        {
            var child = VisualTreeHelper.GetChild(under, i);
            if ((child as Controls.PlaceLane is { Place.Empty: false } lane ? lane : Lane(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>The page as high as all of it, so its stage, light and rows are in one frame; its own content escapes the window's clip.</summary>
    private void SaveBattlegrounds(string folder, string name) => SavePage(_main.PageBattlegrounds, () => _main.PageBattlegrounds.FullHeight, Path.Combine(folder, name));

    /// <inheritdoc cref="SaveBattlegrounds"/>
    private void SaveConstructed(string folder, string name) => SavePage(_main.PageConstructed, () => _main.PageConstructed.FullHeight, Path.Combine(folder, name));

    private void SaveArena(string folder, string name) => SavePage(_main.PageArena, () => _main.PageArena.FullHeight, Path.Combine(folder, name));

    private void SavePage(UserControl page, Func<double> fullHeight, string path)
    {
        _main.UpdateLayout();
        page.Height = fullHeight();
        _main.UpdateLayout();
        SaveFull((FrameworkElement)page.Content, path);
        page.Height = double.NaN;
    }

    /// <summary>Saves a page's whole content (not just what the window shows) on the window background.</summary>
    private static void SaveFull(FrameworkElement content, string path)
    {
        if (content.Parent is ScrollViewer page)
        {
            Controls.PageRowsPanel.BuildAllRows(page);
        }

        const double pad = 40;
        var width = Math.Ceiling(content.ActualWidth + (2 * pad));
        var height = Math.Ceiling(content.ActualHeight + pad);
        // From the page's own left edge, not its descendants' bounds: an element a pixel left of the page (Arena, Recap) shifted
        // the shot right by that pixel and cut the cards' right edge. An absolute viewbox is in the brush's space, which
        // carries the page's offset in its scroll viewer.
        var drawn = VisualTreeHelper.GetDescendantBounds(content);
        var offset = VisualTreeHelper.GetOffset(content);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(content.TryFindResource("Bg") as Brush ?? Brushes.Black, null, new Rect(0, 0, width, height));
            dc.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(offset.X, offset.Y + drawn.Y, content.ActualWidth, content.ActualHeight) },
                null, new Rect(pad, pad / 2, content.ActualWidth, content.ActualHeight));
        }

        var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}

/// <summary>A late game's final board for the rating chart's hover card: stats from three to five digits, a long hero name.</summary>
internal static class WideBoardSample
{
    public static BgGamePoint Apply(BgGamePoint point, CardDb cards) => point with
    {
        HeroName = Hearthpulse.Core.Localization.Loc.Instance.Language == Hearthpulse.Core.Localization.Loc.Russian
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
