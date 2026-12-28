using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>The Arena page (docs/home-table.md): the period's best run on its stage, the five latest runs, all of them when asked, and what the page says without runs.</summary>
public sealed class ArenaPageTests
{
    private static readonly DateTime Day = new(2026, 11, 1, 20, 0, 0, DateTimeKind.Utc);

    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream("""
        [{"id":"HERO_08","dbfId":637,"name":"Jaina","type":"HERO","cardClass":"MAGE"},
         {"id":"A","dbfId":1,"name":"A","cost":5,"type":"MINION","rarity":"COMMON","collectible":true},
         {"id":"B","dbfId":2,"name":"B","cost":2,"type":"MINION","rarity":"LEGENDARY","collectible":true}]
        """u8.ToArray()));

    [Fact]
    public async Task The_stage_holds_the_best_run_and_opens_nothing()
    {
        var vm = await Shown(ArenaRunsScene.Games());

        var game = vm.ArenaBoard.Game;
        Assert.NotNull(game);
        var winner = vm.ArenaRuns.Single(r => r.Key == ArenaRunsScene.FinishedKey);
        Assert.True(winner.Perfect);
        Assert.Equal("LEGENDARY", winner.ResultKey);
        Assert.Equal((ArenaRunsScene.FinishedKey, "5–1", winner.ClassName), (game.Key, game.Place, game.Name));
        // A run is not a game: there is no page to open and nothing to watch.
        Assert.False(vm.ArenaBoard.OpenShown);
        Assert.False(vm.ArenaBoard.WatchShown);
    }

    [Fact]
    public void The_best_run_is_the_most_wins_then_the_fewest_losses_then_the_latest()
    {
        ArenaRun Run(long id, int wins, int losses) => new("MAGE", id, Day.AddDays(id), Day.AddDays(id), wins, losses, true, []);

        Assert.Equal(2, MainViewModel.BestArenaRun([Run(1, 5, 3), Run(2, 7, 3), Run(3, 6, 0)])?.DeckId);
        Assert.Equal(1, MainViewModel.BestArenaRun([Run(1, 7, 1), Run(2, 7, 3)])?.DeckId);
        Assert.Equal(2, MainViewModel.BestArenaRun([Run(1, 7, 3), Run(2, 7, 3)])?.DeckId);
        Assert.Null(MainViewModel.BestArenaRun([]));
    }

    [Fact]
    public async Task Five_runs_stand_on_the_page_and_the_button_shows_all_of_them()
    {
        var vm = await Shown(Enumerable.Range(1, 7).Select(i => Game(i, "Win")));

        Assert.Equal(7, vm.ArenaRuns.Count);
        Assert.Equal(vm.ArenaRuns.Take(MainViewModel.ArenaRunsAtFirst), vm.ArenaRunsShown);
        Assert.Equal(Loc.F("Stats.Arena.AllRuns", 7), vm.ArenaRunsMore);

        vm.ToggleAllArenaRuns.Execute(null);
        Assert.Equal(vm.ArenaRuns, vm.ArenaRunsShown);
        Assert.Equal(Loc.T("Stats.Less"), vm.ArenaRunsMore);

        vm.ToggleAllArenaRuns.Execute(null);
        Assert.Equal(MainViewModel.ArenaRunsAtFirst, vm.ArenaRunsShown.Count);
    }

    [Fact]
    public async Task Five_runs_need_no_button()
    {
        var vm = await Shown(Enumerable.Range(1, 5).Select(i => Game(i, "Loss")));

        Assert.Equal(5, vm.ArenaRunsShown.Count);
        Assert.Empty(vm.ArenaRunsMore);
    }

    [Fact]
    public async Task A_run_shows_the_cards_of_its_deck_or_says_it_has_none()
    {
        var code = DeckString.Encode(new Dictionary<string, int>(StringComparer.Ordinal) { ["A"] = 2, ["B"] = 1 }, "MAGE", "Wild", Cards);
        Assert.NotNull(code);
        var vm = await Shown([Game(1, "Win") with { DeckCode = code }, Game(2, "Win")]);

        Assert.Equal(["B", "A"], vm.ArenaRuns.Single(r => r.Key == "deck:1").Table.Cards.Select(c => c.CardId));
        var without = vm.ArenaRuns.Single(r => r.Key == "deck:2").Table;
        Assert.Empty(without.Cards);
        Assert.Equal(Loc.T("Stats.Arena.NoCardList"), without.Missing);
    }

    [Fact]
    public async Task Without_runs_the_stage_says_whether_there_are_none_at_all_or_none_in_the_period()
    {
        var none = await Shown([]);
        Assert.Null(none.ArenaBoard.Game);
        Assert.Equal(Loc.T("Stats.Arena.NoRunsYet"), none.ArenaBoard.EmptyTitle);
        Assert.Empty(none.ArenaOverview.Figures);

        var old = await Shown([Game(1, "Win") with { StartedAt = DateTime.UtcNow.AddDays(-90), EndedAt = DateTime.UtcNow.AddDays(-90) }]);
        Assert.NotNull(old.ArenaBoard.Game);
        old.SetArenaPeriod.Execute("Week");
        Assert.Null(old.ArenaBoard.Game);
        Assert.Equal(Loc.T("Stats.Arena.NoRunsInPeriod"), old.ArenaBoard.EmptyTitle);
    }

    private static async Task<MainViewModel> Shown(IEnumerable<GameRecord> games)
    {
        var history = HistoryStore.InMemory();
        foreach (var game in games)
        {
            history.Add(game);
        }

        var vm = new MainViewModel(history, new AppSettings(), TestDataFolder.App) { Background = BackgroundWork.Inline };
        vm.SetCards(Cards);
        await vm.RefreshAsync();
        return vm;
    }

    private static GameRecord Game(int run, string result) => new()
    {
        Key = $"arena-{run}",
        StartedAt = Day.AddDays(run),
        EndedAt = Day.AddDays(run).AddMinutes(9),
        Mode = "Arena",
        GameType = "GT_ARENA",
        Format = "FT_WILD",
        Result = result,
        Turns = 7,
        PlayerClass = "MAGE",
        OpponentClass = "PRIEST",
        DeckId = run,
    };
}
