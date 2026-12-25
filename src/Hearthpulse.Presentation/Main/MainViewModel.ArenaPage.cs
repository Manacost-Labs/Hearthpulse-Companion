#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Overlay;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>The Arena page (docs/home-table.md): the best run on its stage, the figures, the runs.</summary>
public sealed partial class MainViewModel
{
    /// <summary>The runs the page shows before the player asks for all of them.</summary>
    internal const int ArenaRunsAtFirst = 5;

    private StageViewModel? _arenaBoard;
    private ArenaOverview _arenaOverview = ArenaOverview.None;
    private IReadOnlyList<ArenaRunRow> _arenaRuns = [];
    private bool _allArenaRuns;
    private RelayCommand? _toggleAllArenaRuns;

    /// <summary>The page's stage: the best run of the chosen Arena and period.</summary>
    public StageViewModel ArenaBoard => _arenaBoard ??= new StageViewModel(this, PageHeroes.Innkeeper);

    public ArenaOverview ArenaOverview { get => _arenaOverview; private set => Set(ref _arenaOverview, value); }

    /// <summary>The runs of the chosen Arena and period, the last one first.</summary>
    public IReadOnlyList<ArenaRunRow> ArenaRuns
    {
        get => _arenaRuns;
        private set
        {
            if (Set(ref _arenaRuns, value))
            {
                Raise(nameof(ArenaRunsShown));
                Raise(nameof(ArenaRunsMore));
            }
        }
    }

    /// <summary>The rows on the page: the first <see cref="ArenaRunsAtFirst"/>, or every run.</summary>
    public IReadOnlyList<ArenaRunRow> ArenaRunsShown => _allArenaRuns || _arenaRuns.Count <= ArenaRunsAtFirst ? _arenaRuns : [.. _arenaRuns.Take(ArenaRunsAtFirst)];

    /// <summary>"All runs: 17" on the button under the rows, "Show less" once they are all there; empty when they fit.</summary>
    public string ArenaRunsMore => _arenaRuns.Count <= ArenaRunsAtFirst ? string.Empty : _allArenaRuns ? Loc.T("Stats.Less") : Loc.F("Stats.Arena.AllRuns", _arenaRuns.Count);

    public RelayCommand ToggleAllArenaRuns => _toggleAllArenaRuns ??= new RelayCommand(() =>
    {
        _allArenaRuns = !_allArenaRuns;
        Raise(nameof(ArenaRunsShown));
        Raise(nameof(ArenaRunsMore));
    });

    /// <summary>The run with the most wins, then the fewest losses, then the latest; null without runs.</summary>
    internal static ArenaRun? BestArenaRun(IEnumerable<ArenaRun> runs) =>
        runs.OrderByDescending(r => r.Wins).ThenBy(r => r.Losses).ThenByDescending(r => r.Started).FirstOrDefault();

    /// <summary>The six cards a run's deck is known by, or that its deck was not saved.</summary>
    private static HomeTable ArenaTableOf(ArenaRun run, CardDb cards)
    {
        var deck = ArenaRunDeck.DeckOf(run) is { } saved ? HomeTable.KnownBy(saved.Cards.Select(c => cards.Get(c.Key)).OfType<Card>()) : [];
        return new HomeTable([], deck, string.Empty, deck.Count > 0 ? string.Empty : Loc.T("Stats.Arena.NoCardList"));
    }

    /// <summary>The best run as the stage shows it: its score where a game has its place, the day, the games and the deck's score.</summary>
    private static HomeStage ArenaStageOf(ArenaRun run, ArenaRunRow row) => new(
        row.Key,
        row.Record,
        IsPlace: true,
        row.ResultKey,
        row.HeroCardId,
        row.ClassName,
        Loc.F("Stats.Arena.BestRunOn", GameWords.Local(run.Started).ToString("d MMMM", Loc.DateCulture)),
        row.DeckAverage.Length > 0 ? $"{row.Status}, {Loc.F("Stats.Arena.StageScore", row.DeckAverage)}" : row.Status,
        string.Empty,
        0,
        row.Table,
        Replay: null)
    {
        IsDeck = true,
        CanOpen = false,
    };

    /// <param name="best">The best run's stage; null without runs.</param>
    /// <param name="any">There are runs in this Arena, only not in the period.</param>
    private void ShowArenaStage(HomeStage? best, bool any)
    {
        if (best is null)
        {
            ArenaBoard.ShowEmpty(Loc.T(any ? "Stats.Arena.NoRunsInPeriod" : "Stats.Arena.NoRunsYet"), Loc.T(any ? "Stats.Ct.NoDecksInPeriodText" : "Stats.Arena.RunsEmpty"));
            return;
        }

        ArenaBoard.Show(best, record: null);
    }
}
