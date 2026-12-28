#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Home;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Replay3D;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// Home (<c>docs/home-table.md</c>): the last game's table on a stage, the rating's band and the games before it by day;
/// for a new player the empty stage and what is ready for the first game.
/// </summary>
public sealed partial class MainViewModel
{
    private bool _showGettingStarted;

    /// <summary>
    /// True once the history was read and holds no games: Home shows the empty stage and the first steps. False before the
    /// first read, so they do not flash for a player who has games.
    /// </summary>
    public bool ShowGettingStarted { get => _showGettingStarted; private set => Set(ref _showGettingStarted, value); }

    private bool _logsReady;

    /// <summary>
    /// Getting started, step 1: Hearthstone was found (it runs) and its log settings need nothing. Not while it is not found:
    /// with no install folder the log check has nothing to read and reports nothing missing.
    /// </summary>
    public bool LogsReady { get => _logsReady; private set => Set(ref _logsReady, value); }

    private HomeGames LoadHomeGames(IReadOnlyList<GameRecord> recent, CardDb cards)
    {
        // Only non-BG rows need the played cards omitted by the history list.
        var shown = _history.WithCards(recent.Take(HomeGames.Shown).ToArray(), static g => !g.IsBattlegrounds);
        return HomeGames.Of(recent, shown, cards, DateTime.Today);
    }

    private HomeGames _homeGames = HomeGames.None;

    public HomeGames HomeGames
    {
        get => _homeGames;
        private set
        {
            if (Set(ref _homeGames, value))
            {
                Raise(nameof(HomeStage));
                Raise(nameof(HomeDays));
            }
        }
    }

    /// <summary>The last game; null before the history is read and without games.</summary>
    public HomeStage? HomeStage => _homeGames.Stage;

    public IReadOnlyList<HomeDay> HomeDays => _homeGames.Days;

    private StageViewModel? _homeBoard;
    private StageViewModel? _bgBoard;
    private StageViewModel? _ctBoard;

    /// <summary>Home's stage: the last game's table, seven empty frames before the first game.</summary>
    public StageViewModel HomeBoard => _homeBoard ??= new StageViewModel(this);

    /// <summary>The Battlegrounds page's stage: the strongest board of the chosen mode and period.</summary>
    public StageViewModel BgBoard => _bgBoard ??= new StageViewModel(this);

    /// <summary>The Standard and Wild pages' stage: the deck played most in the chosen period.</summary>
    public StageViewModel CtBoard => _ctBoard ??= new StageViewModel(this, StageHosts.Innkeeper);

    private void ShowHomeStage()
    {
        if (ShowGettingStarted)
        {
            HomeBoard.ShowEmpty(Loc.T("Main.Home.Empty.Title"), Loc.T("Main.Home.Empty.Text"));
        }
        else
        {
            HomeBoard.Show(HomeStage, _recentGames?.FirstOrDefault(g => g.Key == HomeStage?.Key));
        }
    }

    private void RaiseStageWatch()
    {
        _homeBoard?.RaiseWatch();
        _bgBoard?.RaiseWatch();
    }

    private HomeBand? _homeBand;

    /// <summary>The rating and the week under the stage; null before the history is read and without games.</summary>
    public HomeBand? HomeBand { get => _homeBand; private set => Set(ref _homeBand, value); }

    /// <summary>The mode of the last Battlegrounds game, whose rating Home shows (the page has no Solo / Duos switch), and that rating game by game.</summary>
    private (string Mode, IReadOnlyList<RatingPoint> Points) _homeRating = ("Battlegrounds", []);

    /// <summary>The band from the games read last and the rating as it is known now.</summary>
    private void ShowHomeBand()
    {
        if (_recentGames is not { Count: > 0 } recent)
        {
            HomeBand = null;
            return;
        }

        var duos = _homeRating.Mode == "Duos";
        var now = duos ? DuosRating : SoloRating;
        HomeBand = HomeBand.Of(recent, _homeRating.Points, duos, now == "—" ? string.Empty : now, RatingOffReason, DateTime.Today);
    }
}
