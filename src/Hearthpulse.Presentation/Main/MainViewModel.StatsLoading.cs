using Hearthpulse.Core;
using Hearthpulse.Core.Cards;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

public sealed partial class MainViewModel
{
    private readonly StatisticsHistory _stats;
    private CardDb? _statsCards;
    private string? _statsBgMode;

    /// <summary>Live windows request a mode on entry. Renderers need all modes before creating the window.</summary>
    internal bool DeferStatsUntilShown { get; init; }

    private string? StatsScope => !DeferStatsUntilShown ? "All" : _stats.Visible switch
    {
        StatsPage.Constructed => _ctFormat,
        StatsPage.Battlegrounds => BgMode,
        StatsPage.Arena => "Arena",
        StatsPage.Brawl => "Brawl",
        _ => null,
    };

    private bool ShowingConstructed => !DeferStatsUntilShown || _stats.Visible == StatsPage.Constructed;

    private async Task RefreshMyStatsAsync()
    {
        var cardsChanged = !ReferenceEquals(_statsCards, _cards);
        _statsCards = _cards;
        if (cardsChanged)
        {
            _stats.Invalidate();
        }

        if (DeferStatsUntilShown)
        {
            var pages = _stats.RefreshAsync(Background, StatsScope, _ => RebuildVisiblePage(), _deckList.CurrentGames);
            await Task.WhenAll(pages, RefreshDecksAsync(cardsChanged)).ConfigureAwait(true);
            return;
        }

        await _stats.RefreshAsync(Background, StatsScope, games =>
        {
            _deckList.SetGames(games);
            RebuildMyStats();
        }).ConfigureAwait(true);
        if (_statsBgMode != BgMode)
        {
            RebuildBattlegroundsStats();
        }
    }

    private void RebuildVisiblePage()
    {
        switch (_stats.Visible)
        {
            case StatsPage.Battlegrounds: RebuildBattlegroundsStats(); break;
            case StatsPage.Constructed: RebuildConstructedStats(); break;
            case StatsPage.Arena: RebuildArenaStats(); break;
            case StatsPage.Brawl: RebuildBrawlStats(); break;
            case null: break;
        }
    }

    private void RebuildMyStats()
    {
        RebuildBattlegroundsStats();
        RebuildConstructedPage();
        RebuildArenaStats();
        RebuildBrawlStats();
    }

    private void RunStatsBuild(StatsPage page, Func<CancellationToken, Action> build) =>
        _stats.BuildAsync(page, Background, build).Forget("My Stats build");
}
