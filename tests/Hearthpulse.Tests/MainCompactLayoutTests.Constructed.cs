using Avalonia.Controls;
using Avalonia.VisualTree;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Main.Pages;

namespace Hearthpulse.Tests;

/// <summary>
/// Standard (docs/home-table.md) at every width: the period, the deck on the stage, the figures and the rows of decks keep
/// their room, and the tables under «More» stand in pairs or one over the other.
/// </summary>
public sealed partial class MainCompactLayoutTests
{
    [Theory]
    [MemberData(nameof(Widths))]
    public void Standard_keeps_the_stage_the_figures_and_the_decks_whole(double width, string language) => OnPage(width, language, "Standard", (view, model, compact) =>
    {
        var page = view.GetVisualDescendants().OfType<ConstructedPageView>().Single();

        // What is chosen, then the deck played most in the period.
        var choices = Named<WrapPanel>(page, "Choices");
        Assert.All(choices.Children, c => Inside(c, page));
        Apart(choices.Children, page);
        Assert.True(model.CtBoard.Game!.IsDeck);
        var info = new[] { "StagePlace", "StageName", "StageCaption", "StageHero", "StageOpenMain" }.Select(n => Named<Control>(page, n)).ToList();
        Assert.All(info, c => Inside(c, page));
        Apart(info, page);
        Whole(Named<TextBlock>(page, "StageCaption"));
        Assert.False(Named<Control>(page, "StageShare").IsEffectivelyVisible, "a deck has no board to share");
        Assert.All(page.GetVisualDescendants().OfType<CardStrip>().Where(s => s.IsEffectivelyVisible), s => Inside(s, page));

        // The figures: each whole, none over another.
        var figures = Named<ItemsControl>(page, "CtFigures").GetRealizedContainers().ToList();
        Assert.Equal(model.CtOverview.Figures.Count, figures.Count);
        Assert.All(figures, f => Inside(f, page));
        Apart(figures, page);

        var rows = Shown<Border>(page, "homeRow");
        Assert.Equal(model.DecksShown.Count, rows.Count);
        RowsKeepTheirNames(rows, page);

        Open(view, "CtMore");
        PairsStackWhenNarrow(view);
        GroupRowsKeepTheirText(view, model.CtClasses.Count + model.CtOpponents.Count + model.CtArchetypes.Count + model.CtLengths.Count);
    });
}
