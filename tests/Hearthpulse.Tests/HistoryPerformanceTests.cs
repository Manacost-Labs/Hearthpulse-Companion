using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

public sealed class HistoryPerformanceTests
{
    private static readonly DateTime Now = DateTime.Now;

    private static GameRecord Game(string key, string mode = "Battlegrounds") => new()
    {
        Key = key, Mode = mode, StartedAt = Now.AddMinutes(-20), EndedAt = Now, PlayerClass = "MAGE",
        HeroCardId = "HERO_08", Result = "Win", Format = "FT_STANDARD", Placement = 1, RatingAfter = 6000,
    };

    private static MainViewModel Live(HistoryStore history, BackgroundWork? background = null) =>
        new(history, new AppSettings(), TestDataFolder.App)
        {
            Background = background ?? BackgroundWork.Inline,
            DeferStatsUntilShown = true,
        };

    [Fact]
    public async Task Home_after_four_modes_reads_only_dashboard_data_and_rebuilds_no_hidden_page()
    {
        var history = HistoryStore.InMemory();
        Assert.True(history.Add(Game("ranked", "Ranked") with { DeckName = "Frost" }));
        Assert.True(history.Add(Game("first")));
        var work = new CountWork();
        var model = Live(history, work);
        await model.RefreshAsync();
        await model.LibraryIdleAsync();
        foreach (var page in new[] { "Arena", "Standard", "Brawl", "Battlegrounds", "Overview" })
        {
            model.PageShown(page);
        }

        var decks = model.DeckListBuilds;
        var chart = model.BgRatingChart;
        Assert.Single(chart);
        var reads = new List<string>();
        history.ReadingGames = reads.Add;
        model.PageShown("Battlegrounds");
        Assert.Same(chart, model.BgRatingChart);
        Assert.Empty(reads);
        model.PageShown("Overview");

        // The dashboard asks for full card details only for non-BG games among the visible rows.
        for (var i = 0; i < 16; i++)
        {
            Assert.True(history.Add(Game($"new-{i}")));
        }

        history.UpdateRatingAfter("new-15", 6100);
        work.Pages = 0;
        await model.RefreshAsync();
        await model.LibraryIdleAsync();
        Assert.Equal(["Recent", "RatingHistory", "WithCards"], reads);
        Assert.Contains(model.RatingPoints, point => point.Rating == 6100);
        Assert.Equal(0, work.Pages);
        Assert.Equal(decks, model.DeckListBuilds);
        Assert.Same(chart, model.BgRatingChart);
        model.PageShown("Battlegrounds");
        Assert.Equal(17, model.BgRatingChart.Count);
        Assert.Equal(["Recent", "RatingHistory", "WithCards", "ForStats"], reads);
        Assert.Equal(1, work.Pages);
    }

    [Fact]
    [Trait("Category", "Timing")]
    public void Empty_Arena_cost_does_not_scale_with_unrelated_boards()
    {
        var history = HistoryStore.InMemory();
        var model = Live(history);
        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        model.PageShown("Arena");
        model.PageShown("Overview");
        var board = new string('a', 2048);
        for (var i = 0; i < 512; i++)
        {
            Assert.True(history.Add(Game($"bg-{i}") with { FinalBoard = board }));
        }

        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        var reads = 0;
        history.ReadingGames = _ => reads++;
        var before = GC.GetAllocatedBytesForCurrentThread();
        model.PageShown("Arena");
        var bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(1, reads);
        Assert.Empty(model.ArenaRuns);
        // A warmed empty page needs tens of KiB. The saved board strings alone would exceed 2 MiB.
        Assert.InRange(bytes, 1, 256 * 1024);
    }

    [Fact]
    public async Task Three_period_changes_run_just_the_last_calculations_without_history_reads()
    {
        var history = HistoryStore.InMemory();
        Assert.True(history.Add(Game("old", "Ranked") with { DeckName = "Frost", StartedAt = Now.AddDays(-40) }));
        var work = new CountWork();
        var model = Live(history, work);
        await model.RefreshAsync();
        await model.LibraryIdleAsync();
        model.PageShown("Standard");
        var built = model.DeckListBuilds;
        var reads = 0;
        history.ReadingGames = _ => reads++;
        work.Hold = true;
        model.CtPeriodWeek = true;
        model.CtPeriodMonth = true;
        model.CtPeriodAll = true;
        work.Drain();
        Assert.Equal(0, reads);
        Assert.Equal(1, work.Pages);
        Assert.Equal(2, work.Completed);
        Assert.Equal(built + 1, model.DeckListBuilds);
        Assert.Single(model.CtClasses);
        Assert.Single(model.Decks);
    }

    [Fact]
    public async Task Concurrent_page_requests_share_a_read_but_leaving_the_page_cancels_it()
    {
        var history = HistoryStore.InMemory();
        var reads = 0;
        history.ReadingGames = _ => reads++;
        var stats = new StatisticsHistory(history);
        var work = new CountWork { Hold = true };
        stats.Show("Arena");
        Task Request() => stats.RefreshAsync(work, "Arena", _ => Assert.Fail("Obsolete read applied"));
        var first = Request();
        Assert.Same(first, Request());
        stats.Show("Overview");
        stats.Show("Arena");
        var applied = false;
        var last = stats.RefreshAsync(work, "Arena", _ => applied = true);
        work.Drain();
        await Task.WhenAll(first, last);
        Assert.True(applied);
        Assert.Equal(1, reads);
    }

    [Fact]
    public async Task Cancellation_during_work_stops_the_next_stage_and_the_commit()
    {
        var latest = new LatestWork();
        var started = false;
        await latest.RunAsync(BackgroundWork.Inline, token =>
        {
            started = true;
            Assert.True(latest.Cancel());
            token.ThrowIfCancellationRequested();
            return "finished";
        }, _ => Assert.Fail("Obsolete result applied"));
        Assert.True(started);
        Assert.False(latest.Cancel());
    }

    [Fact]
    public async Task Leaving_Standard_skips_queued_statistics_and_rebuilds_the_table_on_return()
    {
        var history = HistoryStore.InMemory();
        Assert.True(history.Add(Game("old", "Ranked") with { DeckName = "Frost", StartedAt = Now.AddDays(-40) }));
        var work = new CountWork();
        var model = Live(history, work);
        await model.RefreshAsync();
        await model.LibraryIdleAsync();
        model.PageShown("Standard");
        Assert.Single(model.Decks);
        work.Hold = true;
        model.CtPeriodWeek = true;
        model.PageShown("Overview");
        work.Drain();
        Assert.Equal(0, work.Pages);
        Assert.Single(model.HomeDecks);
        Assert.Single(model.Decks);
        model.PageShown("Standard");
        Assert.Empty(model.CtClasses);
        Assert.Empty(model.Decks);
    }

    [Fact]
    public async Task A_failed_page_read_is_retried_on_the_next_visit()
    {
        var history = HistoryStore.InMemory();
        Assert.True(history.Add(Game("bg")));
        var stats = new StatisticsHistory(history);
        stats.Show("Battlegrounds");
        history.ReadingGames = _ => throw new IOException("Synthetic read failure");
        await Assert.ThrowsAsync<IOException>(() => stats.RefreshAsync(BackgroundWork.Inline, "Battlegrounds", _ => Assert.Fail()));
        history.ReadingGames = null;
        IReadOnlyList<GameRecord> shown = [];
        await stats.RefreshAsync(BackgroundWork.Inline, "Battlegrounds", games => shown = games);
        Assert.Equal("bg", Assert.Single(shown).Key);
    }

    [Fact]
    public void Format_stats_keep_deckless_games_and_family_filters_keep_practice_and_friendly_games()
    {
        var history = HistoryStore.InMemory();
        var ranked = Game("ranked", "Ranked") with { DeckName = "Frost" };
        Assert.True(history.Add(ranked));
        Assert.True(history.Add(ranked with { Key = "casual", Mode = "Casual", DeckName = null }));
        Assert.True(history.Add(ranked with { Key = "practice", Mode = "Practice" }));
        Assert.True(history.Add(ranked with { Key = "friendly", Mode = "Friendly" }));
        Assert.True(history.Add(ranked with { Key = "wild", Format = "FT_WILD", DeckName = "Wild" }));
        var model = Live(history);
        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        model.PageShown("Standard");
        Assert.Equal(2, Assert.Single(model.CtClasses).GameCount);
        Assert.Equal(3, model.DeckFamiliesShown.Single(f => f.Format == "FT_STANDARD").Record.Games);
        model.PageShown("Wild");
        Assert.Equal(1, Assert.Single(model.CtClasses).GameCount);
        Assert.True(history.Add(ranked with { Key = "extra" }));
        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        model.PageShown("Standard");
        Assert.Equal(3, Assert.Single(model.CtClasses).GameCount);
        Assert.Equal(4, model.DeckFamiliesShown.Single(f => f.Format == "FT_STANDARD").Record.Games);
    }

    [Fact]
    public void Neighbours_use_the_same_tie_breaker_as_history_and_read_at_most_two_records()
    {
        var history = HistoryStore.InMemory();
        Assert.True(history.Add(Game("a")));
        Assert.True(history.Add(Game("b", "Ranked")));
        Assert.True(history.Add(Game("c", "Arena")));
        var rows = history.Recent();
        var middle = history.Neighbours(rows[1].Key);
        Assert.Equal(2, middle.Position);
        Assert.Equal(3, middle.Total);
        Assert.Equal(rows[0].Key, middle.Newer?.Key);
        Assert.Equal(rows[2].Key, middle.Older?.Key);
        Assert.Null(history.Neighbours("missing").Newer);
    }

    [Fact]
    public void Card_data_arriving_on_Home_redraws_the_previous_page_on_return_without_a_second_query()
    {
        var history = HistoryStore.InMemory();
        Assert.True(history.Add(Game("bg")));
        var model = Live(history);
        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        model.PageShown("Battlegrounds");
        var chart = model.BgRatingChart;
        model.PageShown("Overview");
        using var cards = new MemoryStream("""[{"id":"HERO_08","dbfId":42,"name":"New hero","type":"HERO"}]"""u8.ToArray());
        model.SetCards(CardDb.Parse("enUS", cards));
        Assert.Same(chart, model.BgRatingChart);
        var reads = 0;
        history.ReadingGames = _ => reads++;
        model.PageShown("Battlegrounds");
        Assert.Equal("New hero", Assert.IsType<BgGamePoint>(Assert.Single(model.BgRatingChart)).HeroName);
        Assert.Equal(0, reads);
    }

    [Fact]
    public void Replacing_a_deck_with_a_deckless_game_removes_the_last_family()
    {
        var history = HistoryStore.InMemory();
        Assert.True(history.Add(Game("original", "Ranked") with { DeckName = "Frost" }));
        var model = Live(history);
        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        Assert.Single(model.HomeDecks);
        Assert.True(history.ReplaceGame("original", Game("replacement", "Ranked")));
        Assert.True(model.RefreshAsync().IsCompletedSuccessfully);
        Assert.Empty(model.HomeDecks);
        model.PageShown("Standard");
        Assert.Equal(1, Assert.Single(model.CtClasses).GameCount);
    }

    private sealed class CountWork : BackgroundWork
    {
        private readonly Queue<Action> _jobs = new();
        public bool Hold { get; set; }
        public int Pages { get; set; }
        public int Completed { get; private set; }

        public override Task<T> RunAsync<T>(Func<T> work)
        {
            T Run()
            {
                var value = work();
                if (value is not null)
                {
                    Completed++;
                    if (value is Action)
                    {
                        Pages++;
                    }
                }

                return value;
            }

            if (!Hold)
            {
                return Inline.RunAsync(Run);
            }

            var done = new TaskCompletionSource<T>();
            _jobs.Enqueue(() => done.SetResult(Run()));
            return done.Task;
        }

        public void Drain()
        {
            Pages = 0;
            Completed = 0;
            Hold = false;
            while (_jobs.TryDequeue(out var job))
            {
                job();
            }
        }
    }
}
