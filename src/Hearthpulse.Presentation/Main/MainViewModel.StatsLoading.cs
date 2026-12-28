using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>History snapshots shared by the dashboard and game modes, and the lifetime of each page's background work.</summary>
public sealed partial class MainViewModel
{
    private IReadOnlyList<GameRecord> _allGames = [];
    private enum StatsPage { Battlegrounds, Constructed, Arena, Brawl }

    // My Stats work happens off the UI thread; each page drops a result that a newer rebuild has overtaken.
    private readonly int[] _statsBuilds = new int[Enum.GetValues<StatsPage>().Length];
    private int _statsLoad;
    private volatile bool _statsStale = true;
    private bool _fullHistoryRequested;
    private IReadOnlyList<GameRecord>? _homeDeckGames;
    private string? _statsBgMode;
    private CardDb? _statsCards;

    // Live windows share one full history read, but only build pages the player has visited.
    // Off-screen renders need all the data before they create the window.
    internal bool DeferStatsUntilShown { get; init; }

    private readonly HashSet<StatsPage> _requestedStats = [];
    private bool StatsDeferred => DeferStatsUntilShown && !_fullHistoryRequested;
    private bool NeedsStats(StatsPage page) =>
        !DeferStatsUntilShown || (_statsCards is not null && _homeDeckGames is null && _requestedStats.Contains(page));

    private void RequestStats(StatsPage page, Action build)
    {
        if (!DeferStatsUntilShown)
        {
            return;
        }

        var firstVisit = _requestedStats.Add(page);
        if (StatsDeferred || _statsStale)
        {
            RefreshMyStatsAsync(requireAll: true).Forget("My Stats load");
        }
        else if (firstVisit && NeedsStats(page))
        {
            // With a read still in flight, its completion picks up all requested pages.
            build();
        }
    }

    /// <summary>
    /// Brings the My Stats pages up to date: reloads every game only after the history changed, otherwise rebuilds
    /// just what a new card database or Solo/Duos switch affects (other refreshes, e.g. the History filter, cost nothing).
    /// </summary>
    private async Task RefreshMyStatsAsync(bool requireAll = false)
    {
        if (requireAll && StatsDeferred)
        {
            _fullHistoryRequested = true;
            _statsStale = true;
        }

        if (_statsStale)
        {
            _statsStale = false;
            var load = ++_statsLoad;
            var decksOnly = StatsDeferred;
            IReadOnlyList<GameRecord> games;
            try
            {
                games = await Background.RunAsync(() => decksOnly ? _history.WithDecks() : _history.Recent(int.MaxValue)).ConfigureAwait(true);
            }
            catch
            {
                if (load == _statsLoad)
                {
                    _statsStale = true;
                }

                throw;
            }

            if (load != _statsLoad)
            {
                return;
            }

            // Never use the home page's deck subset to step between matches or calculate other stats.
            _homeDeckGames = decksOnly ? games : null;
            _allGames = decksOnly ? [] : games;
            _statsCards = _cards;
            if (!decksOnly && MatchOpen)
            {
                RefreshMatchNeighbours();
            }

            RebuildMyStats();
        }
        else if (_statsCards is not null && !ReferenceEquals(_statsCards, _cards))
        {
            _statsCards = _cards;
            RebuildMyStats();
        }
        else if (_statsBgMode != BgMode)
        {
            RebuildBattlegroundsStats();
        }
    }

    private void RebuildMyStats()
    {
        RebuildBattlegroundsStats();
        RebuildConstructedPage();
        RebuildArenaStats();
        RebuildBrawlStats();
    }

    /// <summary>Builds a page off the UI thread; the returned action applies the result unless a newer build started.</summary>
    private readonly Lock _statsBuildGate = new();

    private void RunStatsBuild(StatsPage page, Func<Action> build) =>
        BuildStatsPageAsync((int)page, build).Forget("My Stats build");

    private async Task BuildStatsPageAsync(int page, Func<Action> build)
    {
        int generation;
        lock (_statsBuildGate)
        {
            generation = ++_statsBuilds[page];
        }

        try
        {
            var apply = await Background.RunAsync(build).ConfigureAwait(true);
            // Without a UI thread (tests, renders before the window) two builds can finish on two threads: the check and
            // the apply go together, so a stale build never lands after a newer one.
            lock (_statsBuildGate)
            {
                if (generation == _statsBuilds[page])
                {
                    apply();
                }
            }
        }
        catch (Exception ex)
        {
            Diag.Error("My Stats build failed", ex);
        }
    }
}
