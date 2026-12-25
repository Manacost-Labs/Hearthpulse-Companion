using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Main.Pages;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>
/// Home (docs/home-table.md) at every width: the stage's place, name and buttons, the band and the rows of games and decks
/// keep their room and do not run into each other; under 950 of its own width the page is narrow, under 720 small.
/// </summary>
public sealed partial class MainCompactLayoutTests
{
    [Theory]
    [MemberData(nameof(Widths))]
    public void Home_keeps_the_stage_the_games_and_the_decks_whole(double width, string language) => OnPage(width, language, "Overview", (view, model, _) =>
    {
        var page = view.GetVisualDescendants().OfType<OverviewPage>().Single();
        HomeSizesFollowThePage(view);

        // The stage: what is on it stays inside the page and apart; the whole board is drawn smaller rather than cut.
        Assert.NotNull(model.HomeStage);
        var board = Named<BoardStrip>(page, "StageBoard");
        Assert.True(board.IsEffectivelyVisible);
        Inside(board, page);
        var info = new[] { "StagePlace", "StageName", "StageCaption", "StageHero", "StageShare", "StageOpenMain" }.Select(n => Named<Control>(page, n)).ToList();
        Assert.All(info, c => Inside(c, page));
        Apart(info, page);
        Whole(Named<TextBlock>(page, "StageCaption"));

        // The band: the rating and its figures side by side, or one under the other.
        var figures = Shown<ContentControl>(page, "bandFigure");
        Assert.NotEmpty(figures);
        Apart([Named<ContentControl>(page, "BandRating"), Named<TrendLine>(page, "BandLine"), .. figures], page);
        Assert.All(figures, f => Inside(f, page));

        // The games and the decks: a name keeps its room beside or over its table.
        var rows = Shown<Border>(page, "homeRow");
        Assert.Equal(model.HomeDays.Sum(d => d.Games.Count) + model.HomeDecks.Count, rows.Count);
        RowsKeepTheirNames(rows, page);
    });

    /// <summary>The rows of Home, of games or of decks: inside the page, their parts apart, room for the name.</summary>
    private static void RowsKeepTheirNames(IEnumerable<Border> rows, Control page) => Assert.All(rows, row =>
    {
        Inside(row, page);
        var name = Shown<TextBlock>(row, "homeName").Single();
        // In the compact window a name takes a second line.
        Assert.True(name.Bounds.Width >= (name.TextWrapping == TextWrapping.Wrap ? 110 : 130), $"\"{name.Text}\" has {name.Bounds.Width} in a row of {row.Bounds.Width}");
        Apart(((Grid)row.Child!).Children.Where(c => c.IsVisible).ToList(), row);
    });

    /// <summary>The classes of the page's sizes, and that a page back at full width has neither.</summary>
    private static void HomeSizesFollowThePage(MainView view)
    {
        var page = view.GetVisualDescendants().OfType<OverviewPage>().Single();
        var home = Named<Grid>(page, "Home");
        Assert.Equal((page.Bounds.Width < PageWidth.Narrow, page.Bounds.Width < PageWidth.Small), (home.Classes.Contains("homeNarrow"), home.Classes.Contains("homeSmall")));
        Assert.True(page.GetVisualDescendants().OfType<BoardStage>().Single().Bounds.Height > 0, "the stage is laid out");
    }

    private static void Inside(Control control, Control page)
    {
        var box = Box(control, page);
        Assert.True(box.Left >= -0.5 && box.Right <= page.Bounds.Width + 0.5, $"{control.Name ?? Name(control)} {box} leaves the {page.Bounds.Width} wide page");
    }

    private static void Apart(IReadOnlyList<Control> controls, Control page)
    {
        var shown = controls.Where(c => c.IsEffectivelyVisible && c.Bounds.Width > 0).ToList();
        for (var i = 0; i < shown.Count; i++)
        {
            for (var j = i + 1; j < shown.Count; j++)
            {
                var (one, other) = (Box(shown[i], page).Deflate(0.5), Box(shown[j], page).Deflate(0.5));
                Assert.False(one.Intersects(other), $"{shown[i].Name ?? Name(shown[i])} {one} runs into {shown[j].Name ?? Name(shown[j])} {other}");
            }
        }
    }
}
