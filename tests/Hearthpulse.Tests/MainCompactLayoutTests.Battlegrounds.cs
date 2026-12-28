using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Main.Pages;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>
/// Battlegrounds (docs/home-table.md) at every width: the choices, the stage, the rating beside the places and the heroes
/// keep their room; on a small page the rating stands over the places, and a line holds 3, 2 or 1 heroes.
/// </summary>
public sealed partial class MainCompactLayoutTests
{
    [Theory]
    [MemberData(nameof(Widths))]
    public void Battlegrounds_keeps_the_stage_the_places_and_the_heroes_whole(double width, string language) => OnPage(width, language, "Battlegrounds", (view, model, compact) =>
    {
        var page = view.GetVisualDescendants().OfType<BattlegroundsPage>().Single();
        var (narrow, small) = (page.Bounds.Width < PageWidth.Narrow, page.Bounds.Width < PageWidth.Small);

        // What is chosen, then the strongest board of the chosen games.
        var choices = Named<WrapPanel>(page, "Choices");
        Assert.All(choices.Children, c => Inside(c, page));
        Apart(choices.Children, page);
        Assert.NotNull(model.BgBoard.Game);
        Assert.NotNull(Named<Border>(page, "StageHero").Background);
        var board = Named<BoardStrip>(page, "StageBoard");
        Assert.True(board.IsEffectivelyVisible);
        Inside(board, page);
        var info = new[] { "StagePlace", "StageName", "StageCaption", "StageHero", "StageShare", "StageOpenMain" }.Select(n => Named<Control>(page, n)).ToList();
        Assert.All(info, c => Inside(c, page));
        Apart(info, page);
        Whole(Named<TextBlock>(page, "StageCaption"));

        // The rating beside the places, or over them.
        var (rating, places) = (Named<StackPanel>(page, "BgRatingBlock"), Named<StackPanel>(page, "BgPlacesBlock"));
        Apart([rating, places], page);
        Inside(rating, page);
        Inside(places, page);
        Assert.Equal(small, Box(places, page).Top >= Box(rating, page).Bottom - 0.5);
        var lanes = places.GetVisualDescendants().OfType<PlaceLane>().ToList();
        Assert.Equal(8, lanes.Count);
        Assert.All(lanes, l => Assert.True(l.Length <= l.Bounds.Width + 0.5, $"a lane {l.Length} long in {l.Bounds.Width}"));
        Assert.Equal(2, lanes.Sum(l => l.Layout.Count));

        // The heroes' head, then the heroes.
        var (title, columns) = (Named<TextBlock>(page, "BgHeroPerfTitle"), Named<CheckBox>(page, "BgHeroAllColumnsSwitch"));
        Whole(title);
        Apart([title, columns, Named<Border>(page, "BgSortBar")], page);
        Inside(Named<Border>(page, "BgSortBar"), page);
        Assert.Equal(!compact, columns.IsEffectivelyVisible);
        Assert.NotEmpty(model.BgHeroPerf);
        var cells = Named<ItemsControl>(page, "BgHeroCells");
        Assert.Equal(small ? 1 : narrow ? 2 : 3, cells.GetVisualDescendants().OfType<UniformGrid>().Single().Columns);
        var name = cells.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == model.BgHeroPerf[0].Name);
        Assert.Equal(name.Text, ToolTip.GetTip(name));

        // Every column: the table takes the cells' place where it has room; the compact window keeps the cells.
        model.BgHeroAllColumns = true;
        Settle(view);
        var table = Named<StackPanel>(page, "BgHeroTable");
        Assert.Equal((compact, !compact), (cells.IsEffectivelyVisible, table.IsEffectivelyVisible));
        if (!compact)
        {
            Inside(table, page);
            name = table.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == model.BgHeroPerf[0].Name);
            Assert.Equal(name.Text, ToolTip.GetTip(name));
        }
    });

    [Theory]
    [InlineData(420)]
    [InlineData(1040)]
    public void Without_a_rating_the_places_take_the_whole_row(double width) => OnPage(width, "ru", "Battlegrounds", (view, model, _) =>
    {
        var page = view.GetVisualDescendants().OfType<BattlegroundsPage>().Single();
        Assert.Null(model.BgOverview.Rating);
        Assert.False(Named<StackPanel>(page, "BgRatingBlock").IsEffectivelyVisible);
        var places = Named<StackPanel>(page, "BgPlacesBlock");
        var row = (Grid)places.Parent!;
        Assert.Equal((0, row.Bounds.Width), (Math.Round(places.Bounds.Left), places.Bounds.Width));
    }, rated: false);
}
