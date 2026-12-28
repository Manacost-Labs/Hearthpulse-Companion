using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// The Battlegrounds page's models (docs/home-table.md): which board is the strongest, what the rating and the average
/// place say in each period, the games on a place's lane and how long the lane is.
/// </summary>
public sealed class BattlegroundsPageTests
{
    private static readonly DateTime Now = DateTime.Now;

    private static GameRecord Game(string key, int daysAgo, int place, string mode = "Battlegrounds", int? rating = null, params (int Attack, int Health)[] board) => new()
    {
        Key = key, StartedAt = Now.AddDays(-daysAgo).AddMinutes(-30), EndedAt = Now.AddDays(-daysAgo).AddMinutes(-10), Mode = mode, Placement = place, HeroCardId = "HERO_" + key,
        RatingBefore = rating - 50, RatingAfter = rating,
        FinalBoard = board.Length == 0 ? null : "[" + string.Join(',', board.Select(m => "{\"id\":\"M1\",\"atk\":" + m.Attack + ",\"hp\":" + m.Health + ",\"gold\":false}")) + "]",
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
    public void Deferred_home_decks_include_old_games_and_open_with_their_full_record()
    {
        var history = HistoryStore.InMemory();
        var ranked = Game("deck-old", 4, 0, mode: "Ranked") with
        {
            DeckName = "Old favourites", PlayerClass = "MAGE", Format = "FT_STANDARD", Result = "Loss",
        };
        Assert.True(history.Add(ranked));
        for (var i = 0; i < 400; i++)
        {
            Assert.True(history.Add(Game($"other-{i}", 1, 1)));
        }

        Assert.True(history.Add(ranked with { Key = "deck-new", StartedAt = Now.AddMinutes(-20), EndedAt = Now, Result = "Win" }));
        var model = new MainViewModel(history, new AppSettings(), TestDataFolder.App)
        {
            Background = BackgroundWork.Inline,
            DeferStatsUntilShown = true,
        };
        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        var deck = Assert.Single(model.HomeDecks);
        Assert.Equal(0.5.ToString("P0", CultureInfo.CurrentCulture), deck.WinRate);
        Assert.Equal(2, Assert.Single(model.DeckFamiliesShown).Record.Games);
        Assert.Empty(model.Decks);
        Assert.True(model.OpenDeckPage(deck.Key));
        model.PageShown("Standard");
        Assert.Equal(deck.Key, Assert.Single(model.Decks).Key);
        Assert.True(model.DeckOpen);
    }

    [Fact]
    public void The_dashboard_defers_full_history_and_only_builds_the_stats_pages_visited()
    {
        var history = HistoryStore.InMemory();
        Assert.True(history.Add(Game("old", 2, 1, rating: 6000, board: [(100, 100)])));
        for (var i = 0; i < 400; i++)
        {
            Assert.True(history.Add(Game($"other-{i}", 1, 0, mode: "Standard")));
        }

        var model = new MainViewModel(history, new AppSettings(), TestDataFolder.App)
        {
            Background = BackgroundWork.Inline,
            DeferStatsUntilShown = true,
        };
        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        Assert.NotEmpty(model.Recent);
        model.PageShown("History");
        model.PageShown("Settings");
        Assert.Empty(model.BgRatingChart);
        Assert.Null(model.BgBoard.Game);

        Assert.True(history.Add(Game("new", 0, 2, rating: 6050, board: [(1, 1)])));
        model.PageShown("Arena");
        Assert.Empty(model.BgRatingChart);
        model.PageShown("Battlegrounds");
        Assert.Equal("old", model.BgBoard.Game?.Key);
        Assert.Equal(2, model.BgRatingChart.Count);
        var chart = model.BgRatingChart;
        model.PageShown("Overview");
        model.PageShown("Battlegrounds");
        Assert.Same(chart, model.BgRatingChart);

        Assert.True(history.Add(Game("another", 0, 1, rating: 6100)));
        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        Assert.Equal(3, model.BgRatingChart.Count);
    }

    [Fact]
    public void The_strongest_board_has_the_most_attack_and_health_and_of_two_equal_ones_is_the_later()
    {
        GameRecord[] games =
        [
            Game("wide", 1, 1, board: [(10, 10), (10, 10), (10, 10)]), Game("old", 9, 3, board: [(50, 50)]), Game("late", 2, 5, board: [(1, 99)]),
            Game("huge", 3, 1, board: [(int.MaxValue, 1), (int.MaxValue, 1)]), Game("none", 0, 1),
        ];
        string? Strongest(params GameRecord[] of) => BattlegroundsStats.StrongestBoard(of)?.Key;

        Assert.Equal("late", Strongest(games[0], games[1], games[2], games[4]));
        Assert.Equal("huge", Strongest(games));
        Assert.Null(Strongest(games[4]));
        Assert.Null(Strongest(games[3] with { FinalBoard = "broken" }));
        Assert.Equal("zero", Strongest(Game("zero", 1, 1, board: [(0, 0)])));
    }

    [Fact]
    public void The_board_score_counts_only_minions_that_can_appear_on_the_chart()
    {
        var mixed = Game("mixed", 1, 1) with
        {
            FinalBoard = """
                [null, 1, {}, {"id":false,"atk":99}, {"id":"","atk":99}, {"id":"M1","hp":4,"gold":true},
                 {"id":"M2","atk":3,"hp":"unknown","marks":["TAUNT"]}]
                """,
        };
        var stronger = Game("stronger", 2, 1, board: [(4, 4)]);

        Assert.Same(stronger, BattlegroundsStats.StrongestBoard([mixed, stronger]));
        Assert.Same(mixed, BattlegroundsStats.StrongestBoard([mixed, Game("weaker", 2, 1, board: [(3, 3)])]));
        Assert.Equal(2, BattlegroundsStats.BoardSize(mixed));
        var minions = BattlegroundsStats.FinalBoard(mixed);
        Assert.Equal([("M1", 0, 4, true), ("M2", 3, 0, false)], minions.Select(m => (m.CardId, m.Attack, m.Health, m.Golden)));
        Assert.Equal(0, BattlegroundsStats.BoardSize(mixed with { FinalBoard = "{}" }));
    }

    [Fact]
    public void Chart_boards_skip_invalid_recordings_and_reuse_minions_on_the_next_hover() => LocBindingTests.Headless.Run(() =>
    {
        var game = Game("saved", 3, 1, rating: 6100, board: [(3, 4), (5, 6)]);
        var empty = Game("empty", 2, 2, rating: 6170) with { FinalBoard = "[]" };
        var broken = Game("broken", 1, 3, rating: 6200) with { FinalBoard = "broken" };
        var chart = Page(game, empty, broken).BgRatingChart.Cast<BgGamePoint>().ToArray();

        Assert.Equal([2, 0, 0], chart.Select(p => p.Board.Count));
        Assert.False(DisplayRules.Truthy(chart[1].Board));
        Assert.False(DisplayRules.Truthy(chart[2].Board));
        var board = chart[0].Board;
        Assert.True(DisplayRules.Truthy(board));
        Assert.Equal([(3, 4), (5, 6)], board.Select(m => (m.Attack, m.Health)));
        Assert.Same(board[0], board.First());
    });

    [Fact]
    public void The_stage_follows_the_mode_and_the_period_and_says_why_it_is_empty() => LocBindingTests.Headless.Run(() =>
    {
        var model = Page(Game("old", 20, 1, board: [(9, 9)]), Game("new", 2, 4, board: [(5, 5)]), Game("bare", 1, 2));
        Assert.Equal(("old", Loc.T("Stats.Bg.Strongest"), false), (model.BgBoard.Game?.Key, model.BgBoard.Game?.Name, model.BgBoard.Empty));

        model.SetBgPeriod.Execute("Week");
        Assert.Equal("new", model.BgBoard.Game?.Key);
        // Home's stage is the last game's, whatever Battlegrounds shows.
        Assert.Equal("bare", model.HomeBoard.Game?.Key);

        model.SetBgMode.Execute("Duos");
        Assert.Equal((null, true, Loc.T("Stats.Bg.NoneYet"), Loc.T("Stats.Bg.NoneYetText")), (model.BgBoard.Game, model.BgBoard.Empty, model.BgBoard.EmptyTitle, model.BgBoard.EmptyText));
        Assert.Equal(BgOverview.None, model.BgOverview);

        Assert.Equal(Loc.T("Stats.Bg.NoBoards"), Page(Game("bare", 1, 2)).BgBoard.EmptyTitle);
        model = Page(Game("old", 20, 1, board: [(9, 9)]));
        model.SetBgPeriod.Execute("Week");
        Assert.Equal(Loc.T("Stats.Bg.NoneInPeriod"), model.BgBoard.EmptyTitle);
    });

    [Fact]
    public void The_rating_names_its_record_over_all_games_and_its_highest_in_a_period()
    {
        BgOverview Of(StatsPeriod period, params GameRecord[] games) => BgOverview.Of(BattlegroundsStats.Summary(games, duos: false), games, games[^1].RatingAfter, duos: false, period);
        // 5 950 before the first, 6 500 after the last: the change is all of it, games not read between them too.
        var (low, high) = (Game("low", 2, 6, rating: 6000), Game("high", 1, 1, rating: 6500));

        var record = Of(StatsPeriod.All, low, high).Rating!;
        Assert.Equal((6500.ToString("N0", CultureInfo.CurrentCulture), Loc.T("Stats.Bg.RatingRecord"), Loc.F("Main.Home.Band.AllTime", 550)), (record.Value, record.Line1, record.Line2));
        Assert.Equal(Loc.F("Stats.Bg.RatingWithRecord", 6500), Of(StatsPeriod.All, high, low).Rating!.Line1);

        // A period's highest is not a record.
        var week = Of(StatsPeriod.Week, low, high).Rating!;
        Assert.Equal((Loc.T("Stats.Bg.Rating"), Loc.F("Stats.Bg.ChangeWeek", 550)), (week.Line1, week.Line2));
        Assert.Equal((Loc.F("Stats.Bg.RatingWithHighest", 6500), Loc.F("Stats.Bg.ChangeThisMonth", 550)), (Of(StatsPeriod.Season, high, low).Rating!.Line1, Of(StatsPeriod.Season, high, low).Rating!.Line2));
        Assert.Null(Of(StatsPeriod.All, Game("unrated", 1, 3)).Rating);
    }

    [Fact]
    public void The_average_place_goes_with_the_share_of_the_top_half()
    {
        GameRecord[] solo = [Game("a", 1, 1), Game("b", 1, 4), Game("c", 1, 5), Game("d", 1, 8)];
        var place = BgOverview.Of(BattlegroundsStats.Summary(solo, duos: false), solo, null, duos: false, StatsPeriod.All).Place!;
        Assert.Equal((4.5.ToString("0.00", CultureInfo.CurrentCulture), Loc.F("Stats.Bg.TopHalf", 0.5, 4)), (place.Value, place.Line2));

        // Duos: four teams, the top half is two of them.
        GameRecord[] duos = [Game("a", 1, 2, "Duos"), Game("b", 1, 3, "Duos"), Game("c", 1, 4, "Duos"), Game("d", 1, 4, "Duos")];
        Assert.Equal(Loc.F("Stats.Bg.TopHalf", 0.25, 2), BgOverview.Of(BattlegroundsStats.Summary(duos, duos: true), duos, null, duos: true, StatsPeriod.All).Place!.Line2);
    }

    [Fact]
    public void A_place_keeps_its_latest_games_newest_first() => LocBindingTests.Headless.Run(() =>
    {
        var model = Page([.. Enumerable.Range(1, BgPlaceGame.Kept + 5).Select(i => Game("g" + i, i, 2, rating: 6000)), Game("first", 3, 1)]);
        var second = model.BgPlaces[1];
        Assert.Equal((BgPlaceGame.Kept + 5, BgPlaceGame.Kept + 5, BgPlaceGame.Kept), (second.Count, second.Most, second.Games.Count));
        Assert.Equal(["g1", "g2", "g3"], second.Games.Take(3).Select(g => g.Key));
        Assert.Contains("+50", second.Games[0].Spoken, StringComparison.Ordinal);
        Assert.Equal((1, BgPlaceGame.Kept + 5, "first"), (model.BgPlaces[0].Count, model.BgPlaces[0].Most, Assert.Single(model.BgPlaces[0].Games).Key));
        Assert.True(model.BgPlaces[7].Empty);
        Assert.Empty(model.BgPlaces[7].Games);
    });

    [Theory]
    // Every game has a portrait while the most common place fits: 28 wide, 4 apart.
    [InlineData(3, 10, 400, 92, 3)]
    [InlineData(10, 10, 400, 316, 10)]
    // More games than portraits fit: the most common place fills the lane, the others keep their share of it.
    [InlineData(100, 100, 400, 400, 12)]
    [InlineData(50, 100, 400, 198, 6)]
    // One game among very many still stands on a lane of its own size.
    [InlineData(1, 500, 400, 28, 1)]
    [InlineData(0, 10, 400, 0, 0)]
    [InlineData(3, 10, 0, 0, 0)]
    public void A_lane_is_as_long_as_its_share_and_holds_the_portraits_that_fit(int count, int most, double room, double length, int shown)
    {
        var lane = PlaceLaneGeometry.Length(count, most, room, 28);
        Assert.Equal((length, shown), (lane, PlaceLaneGeometry.Shown(count, lane, 28)));
    }
}
