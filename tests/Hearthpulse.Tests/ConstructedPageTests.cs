using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Stats;

namespace Hearthpulse.Tests;

/// <summary>
/// The Standard and Wild pages' models (docs/home-table.md): the decks and the deck on the stage follow the period, the
/// figures say what the games tell, the rows open and close.
/// </summary>
public sealed class ConstructedPageTests
{
    private static readonly DateTime Now = DateTime.Now;

    private static GameRecord Game(string deck, double daysAgo, string result = "Win", string format = "FT_STANDARD", string? rank = null, bool? first = null) => new()
    {
        Key = $"{deck}-{daysAgo.ToString(CultureInfo.InvariantCulture)}", StartedAt = Now.AddDays(-daysAgo).AddMinutes(-10), EndedAt = Now.AddDays(-daysAgo), Mode = "Ranked", Format = format, Result = result,
        Turns = 8, PlayerClass = "MAGE", OpponentClass = "PRIEST", DeckName = deck, Rank = rank, WentFirst = first,
    };

    private static MainViewModel Page(params GameRecord[] games)
    {
        var history = HistoryStore.InMemory();
        Assert.All(games, g => Assert.True(history.Add(g)));
        var model = new MainViewModel(history, new AppSettings { ReadGameMemory = true }, TestDataFolder.App) { Background = BackgroundWork.Inline, GameMemorySupported = true };
        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        return model;
    }

    [Fact]
    public void The_decks_and_the_stage_are_those_of_the_period()
    {
        var model = Page(
            Game("Old", 40), Game("Old", 41), Game("Old", 42), Game("Old", 44), Game("Both", 43, "Loss"),
            Game("Both", 1), Game("Both", 2), Game("New", 0.5, "Loss"), Game("Wild", 0.2, format: "FT_WILD"));

        Assert.Equal(["New", "Both", "Old"], model.Decks.Select(d => d.Name));
        Assert.Equal("Old", model.CtBoard.Game!.Name);

        model.CtPeriodWeek = true;
        Assert.Equal(["New", "Both"], model.Decks.Select(d => d.Name));
        var stage = model.CtBoard.Game!;
        // The loss of 43 days ago is not in the week.
        Assert.Equal(("Both", 1.0.ToString("P0", CultureInfo.CurrentCulture), $"{Loc.P("Stats.Games", 2)}, 2–0"), (stage.Name, stage.Place, stage.Rating));
        Assert.Equal(model.Decks[1].Key, stage.Key);

        // The deck's own page keeps every game.
        model.OpenDeck.Execute(stage.Key);
        Assert.True(model.DeckOpen);
        Assert.Equal(3, model.DeckFamiliesShown.Single(f => f.Key == stage.Key).Games.Count);
    }

    [Fact]
    public void A_stage_without_a_deck_says_whether_the_period_is_to_blame()
    {
        var none = Page(Game("Wild", 1, format: "FT_WILD"));
        Assert.True(none.CtBoard.Empty);
        Assert.Equal(Loc.T("Stats.Ct.NoDecksYet"), none.CtBoard.EmptyTitle);
        Assert.Equal((string.Empty, 0), (none.CtOverview.Played, none.CtOverview.Figures.Count));

        var old = Page(Game("Old", 40));
        Assert.False(old.CtBoard.Empty);
        old.CtPeriodWeek = true;
        Assert.True(old.CtBoard.Empty);
        Assert.Equal(Loc.T("Stats.Ct.NoDecksInPeriod"), old.CtBoard.EmptyTitle);
        Assert.False(old.CtBoard.EmptyFrames, "no minions stand on a deck's stage");
    }

    [Fact]
    public void Five_decks_are_listed_and_the_rest_on_request()
    {
        var model = Page([.. Enumerable.Range(1, 7).Select(i => Game("Deck " + i, i))]);

        Assert.Equal((7, MainViewModel.DecksAtFirst), (model.Decks.Count, model.DecksShown.Count));
        Assert.Equal(Loc.F("Main.Ct.AllDecks", 7), model.DecksMore);

        model.ToggleAllDecks.Execute(null);
        Assert.Equal((7, Loc.T("Stats.Less")), (model.DecksShown.Count, model.DecksMore));

        model.ToggleAllDecks.Execute(null);
        Assert.Equal(MainViewModel.DecksAtFirst, model.DecksShown.Count);
        Assert.Equal(string.Empty, Page(Game("Only", 1)).DecksMore);
    }

    [Fact]
    public void The_figures_are_the_rank_the_win_rate_the_streak_and_the_length()
    {
        GameRecord[] games =
        [
            Game("a", 0.1, rank: "Gold 5", first: true), Game("a", 0.2, first: true), Game("a", 0.3, "Loss", rank: "Platinum 9", first: false),
            Game("a", 0.4), Game("a", 0.5), Game("a", 0.6),
        ];
        var overview = CtOverview.Of(ConstructedStats.Summary(games), games);

        Assert.StartsWith(Loc.P("Stats.Games", 6) + ", ", overview.Played, StringComparison.Ordinal);
        Assert.Equal([Loc.T("Stats.Ct.FigureRank"), Loc.F("Main.Home.Band.WinRate", "5–1"), Loc.P("Stats.Ct.FigureWins", 2), Loc.T("Stats.Ct.FigureTurns")],
            overview.Figures.Select(f => f.Line1));
        Assert.Equal(["Gold 5", (5 / 6.0).ToString("P0", CultureInfo.CurrentCulture), "2", 8.0.ToString("0.0", CultureInfo.CurrentCulture)], overview.Figures.Select(f => f.Value));
        Assert.Contains("9", overview.Figures[0].Line2, StringComparison.Ordinal);
        Assert.Equal(["2–0", "0–1"], overview.Turns.Select(t => t.Line2));
    }

    [Fact]
    public void Figures_say_nothing_the_games_do_not_tell()
    {
        GameRecord[] one = [Game("a", 0.1, "Loss")];

        // No rank was read, one loss is not a streak, and a win rate over one game says so.
        var overview = CtOverview.Of(ConstructedStats.Summary(one), one);
        Assert.Equal([Loc.F("Main.Home.Band.WinRate", "0–1"), Loc.T("Stats.Ct.FigureTurns")], overview.Figures.Select(f => f.Line1));
        Assert.Equal(Loc.T("Deck.Versions.FewGames"), overview.Figures[0].Line2);
        Assert.Empty(overview.Turns);
        Assert.Same(CtOverview.None, CtOverview.Of(ConstructedStats.Summary([]), []));
    }

    [Fact]
    public void A_deck_of_a_period_keeps_its_name_and_versions_and_counts_only_the_periods_games()
    {
        GameRecord[] games = [Game("a", 9, "Loss"), Game("a", 3), Game("a", 1), Game("b", 8)];
        var families = DeckFamilies.Build(DeckFamilies.Versions(games), []);
        var week = new HashSet<GameRecord>(games.Where(g => g.StartedAt > Now.AddDays(-7)), ReferenceEqualityComparer.Instance);

        var family = Assert.Single(DeckFamilies.In(families, week));
        var whole = families.Single(f => f.Key == family.Key);
        Assert.Equal((2, 2, 0), (family.Games.Count, family.Record.Wins, family.Record.Losses));
        Assert.Equal((whole.Name, whole.Versions, games[2].StartedAt), (family.Name, family.Versions, family.LastPlayed));
        Assert.Equal((2, 1), (whole.Record.Wins, whole.Record.Losses));
        Assert.Same(whole, DeckFamilies.In(families, games.ToHashSet(ReferenceEqualityComparer.Instance as IEqualityComparer<GameRecord>))[0]);
    }
}
