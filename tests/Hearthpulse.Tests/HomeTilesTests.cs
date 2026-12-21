using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// Home's headline tiles are the same in both apps (the shared view model): the games tile counts every recorded game,
/// not only the 400 the lists read, and the solo rating shows the last one the history kept before the game reports one.
/// The Avalonia app had neither until December 2026. Graphite (design review 3) made them the mockup's KPI strip: games,
/// win rate of 7 days with its change, Battlegrounds place of 7 days, rating, a muted "—" with a hint where nothing is.
/// </summary>
public sealed class HomeTilesTests
{
    [Fact]
    public async Task All_time_counts_every_game_and_the_rating_comes_from_the_history_before_the_game_reports_one()
    {
        var history = HistoryStore.InMemory();
        var start = new DateTime(2026, 11, 1, 12, 0, 0);
        for (var i = 0; i < 450; i++)
        {
            history.Add(new GameRecord
            {
                Key = "home-tiles-" + i.ToString(CultureInfo.InvariantCulture),
                StartedAt = start.AddMinutes(i * 30),
                EndedAt = start.AddMinutes((i * 30) + 20),
                Mode = "Battlegrounds",
                GameType = "GT_BATTLEGROUNDS",
                Result = i == 449 ? GameRecord.AbandonedResult : "Win",
                Placement = i == 449 ? 0 : 3,
                RatingBefore = 6000 + i,
                RatingAfter = i == 449 ? null : 6001 + i,
            });
        }

        var vm = new MainViewModel(history, new AppSettings(), TestDataFolder.App) { Background = BackgroundWork.Inline };
        await vm.RefreshAsync();

        Assert.Equal(449, vm.HistoryCount);
        Assert.Equal(6449.ToString("N0", CultureInfo.CurrentCulture), vm.SoloRating);
        Assert.Equal(4, vm.OverviewTiles.Count);
        Assert.Equal(Loc.T("Main.Tile.SoloRating"), vm.OverviewTiles[3].Label);
        Assert.Equal(vm.SoloRating, vm.OverviewTiles[3].Value);
        Assert.Equal((Loc.T("Main.Tile.Games"), 449.ToString("N0", CultureInfo.CurrentCulture)), (vm.OverviewTiles[0].Label, vm.OverviewTiles[0].Value));
    }

    [Fact]
    public void The_strip_shows_the_week_and_its_change_and_a_muted_dash_where_nothing_is()
    {
        var today = new DateTime(2026, 12, 17);
        var n = 0;
        GameRecord Game(DateTime at, string result, string mode = "Ranked", int place = 0) => new()
        {
            Key = "strip-" + (n++).ToString(CultureInfo.InvariantCulture), StartedAt = at, EndedAt = at.AddMinutes(10), Mode = mode, Result = result, Placement = place,
        };

        // This week 3-1 (75 %), the week before 1-1 (50 %): +25 points, green; no Battlegrounds game this week.
        var games = new[]
        {
            Game(today.AddHours(10), "Win"), Game(today.AddDays(-1), "Win"), Game(today.AddDays(-2), "Win"), Game(today.AddDays(-6), "Loss"),
            Game(today.AddDays(-8), "Win"), Game(today.AddDays(-13), "Loss"), Game(today.AddDays(-20), "Win", "Battlegrounds", 2),
        };
        var tiles = MainViewModel.HomeTiles(games, 1234, today);

        Assert.Equal(3, tiles.Length);
        Assert.Equal(1234.ToString("N0", CultureInfo.CurrentCulture), tiles[0].Value);
        Assert.StartsWith(Loc.F("Main.Tile.TodayLine", 1), tiles[0].Detail, StringComparison.Ordinal);
        Assert.Equal(0.75.ToString("P0", CultureInfo.CurrentCulture), tiles[1].Value);
        Assert.Equal((0, 1, false), (tiles[1].Sign, tiles[1].DetailSign, tiles[1].Missing));
        Assert.EndsWith(Loc.F("Main.Tile.WinRateChange", 25), tiles[1].Detail, StringComparison.Ordinal);
        Assert.Equal(("—", Loc.T("Main.Tile.NoBgWeek"), true), (tiles[2].Value, tiles[2].Detail, tiles[2].Missing));

        // Nothing this week: the win rate is a muted dash too; Battlegrounds places 1 and 6 average 3.5, half in the top 4.
        tiles = MainViewModel.HomeTiles([Game(today, "Win", "Battlegrounds", 1), Game(today.AddDays(-3), "Loss", "Battlegrounds", 6)], 2, today);
        Assert.Equal(("—", true), (tiles[1].Value, tiles[1].Missing));
        Assert.Equal(3.5.ToString("0.0", CultureInfo.CurrentCulture), tiles[2].Value);
        Assert.Equal(Loc.F("Main.Tile.Top4Week", 0.5), tiles[2].Detail);
    }

    /// <summary>
    /// Your decks keep each banner at least 260 wide in both apps (the WPF list had three in a row at any width, which
    /// left the deck name a few letters at the minimum window).
    /// </summary>
    [Theory]
    [InlineData(200, 1)]
    [InlineData(543, 1)]
    [InlineData(544, 2)]
    [InlineData(722, 2)]
    [InlineData(816, 3)]
    [InlineData(2000, 3)]
    public void Deck_banners_in_a_row_keep_their_width(double width, int columns) => Assert.Equal(columns, HomeDeck.ColumnsFor(width));
}
