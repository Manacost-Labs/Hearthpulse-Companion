#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;
using Hearthpulse.App.Main.Match;
using Hearthpulse.App.Main.Share;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Main.Match;
using Hearthpulse.UI.Main.Share;
#endif
using Hearthpulse.Core;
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
    public bool ShowGettingStarted
    {
        get => _showGettingStarted;
        private set
        {
            if (Set(ref _showGettingStarted, value))
            {
                Raise(nameof(HomeStageEmpty));
                Raise(nameof(HomeStageHost));
            }
        }
    }

    private bool _logsReady;

    /// <summary>
    /// Getting started, step 1: Hearthstone was found (it runs) and its log settings need nothing. Not while it is not found:
    /// with no install folder the log check has nothing to read and reports nothing missing.
    /// </summary>
    public bool LogsReady { get => _logsReady; private set => Set(ref _logsReady, value); }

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
                RaiseHomeWatch();
            }
        }
    }

    /// <summary>The last game; null before the history is read and without games.</summary>
    public HomeStage? HomeStage => _homeGames.Stage;

    public IReadOnlyList<HomeDay> HomeDays => _homeGames.Days;

    /// <summary>The empty stage: seven frames waiting for the first board.</summary>
    public bool HomeStageEmpty => ShowGettingStarted;

    /// <summary>Bob on the empty stage; null for a player with games, or the hidden picture loads the image catalogue before the first frame.</summary>
    public string? HomeStageHost => ShowGettingStarted ? "TB_BaconShopBob" : null;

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

    /// <summary>
    /// The stage's 3D button shows for a game whose replay file the player can play, as on the match page
    /// (<see cref="MatchViewModel.ShowReplay3D"/>). Without it "Open the game" is the stage's main button.
    /// </summary>
    public bool HomeWatchShown => _replayPlayer is not null && ReplayPlayerServer.Serves(ReplayShelf.Recent, HomeStage?.Replay);

    /// <summary>The board can be drawn: a pack of the player's own, or the site's downloaded.</summary>
    public bool HomeWatchReady => !ShowReplayPack || _packStatus.State == ReplayPackState.Ready;

    public string HomeWatchText => HomeWatchReady ? Loc.T("Main.Home.Watch")
        : ReplayPackBusy ? Loc.F("Main.Home.Watch.Preparing", _packStatus.Percent)
        : Loc.T("Main.Home.Watch.Prepare");

    public string HomeWatchTip => Loc.T(HomeWatchReady ? "Main.Home.Watch.Tip" : "Main.Home.Watch.PrepareTip");

    private void RaiseHomeWatch()
    {
        Raise(nameof(HomeWatchShown));
        Raise(nameof(HomeWatchReady));
        Raise(nameof(HomeWatchText));
        Raise(nameof(HomeWatchTip));
    }

    /// <summary>
    /// The button while the board is not ready: the download starts (unless it is on), and the view opens Settings → Data at
    /// the 3D replay's card, which shows how it goes and why it cannot.
    /// </summary>
    public void PrepareHomeReplay3D()
    {
        if (CanDownloadReplayPack)
        {
            DownloadReplayPack.Execute(null);
        }
    }

    /// <summary>The stage's game for the 3D window, from its first step; null when its file is gone.</summary>
    public async Task<Replay3DViewModel?> HomeReplay3DAsync()
    {
        if (_replayPlayer is not { } server || HomeStage is not { Replay: { } name } stage)
        {
            return null;
        }

        var language = Loc.Instance.Language;
        var (state, url) = await Background.RunAsync(() =>
        {
            var now = server.State;
            return server.Locate(ReplayShelf.Recent, name) is { } found ? (now, server.UrlFor(found, name, language, 0)) : (now, (Uri?)null);
        }).ConfigureAwait(true);
        if (url is null)
        {
            Diag.Info($"3D replay from Home: {name} is gone");
            return null;
        }

        if (state == ReplayPlayerState.NoAssets && await server.SiteReachableAsync(fresh: false).ConfigureAwait(true))
        {
            state = ReplayPlayerState.Ready;
        }

        return new Replay3DViewModel(server, name, $"{stage.Name}, {stage.Place}", url, state, Settings.HearthstonePath) { Background = Background };
    }

    /// <summary>The share window of the stage's board; null when the game kept none.</summary>
    public ShareViewModel? HomeBoardShare() => BoardShare(_recentGames?.FirstOrDefault(g => g.Key == HomeStage?.Key));
}
