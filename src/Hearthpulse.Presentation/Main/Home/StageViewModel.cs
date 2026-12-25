#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Match;
using Hearthpulse.App.Main.Share;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Match;
using Hearthpulse.UI.Main.Share;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Replay3D;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Home;
#else
namespace Hearthpulse.UI.Main.Home;
#endif

/// <summary>
/// A stage (<c>BoardStage</c>): one game's table with its buttons, or the empty frames and why. Home shows the last game on
/// one, Battlegrounds the strongest board of the chosen games, Standard and Wild the deck played most, Arena the best run.
/// </summary>
public sealed class StageViewModel : Observable
{
    private readonly MainViewModel _main;
    private readonly string _host;
    private GameRecord? _record;
    private HomeStage? _game;
    private bool _empty;
    private string _emptyTitle = string.Empty;
    private string _emptyText = string.Empty;

    /// <param name="main">The page's model.</param>
    /// <param name="host">Who stands on the empty stage: Bob with his seven frames, or another with none.</param>
    internal StageViewModel(MainViewModel main, string host = PageHeroes.Bob)
    {
        _main = main;
        _host = host;
    }

    /// <summary>Null before the history is read and on an empty stage.</summary>
    public HomeStage? Game
    {
        get => _game;
        private set
        {
            if (Set(ref _game, value))
            {
                RaiseWatch();
                Raise(nameof(Open));
                Raise(nameof(OpenText));
                Raise(nameof(OpenTip));
            }
        }
    }

    /// <summary>No game to show: why, and who waits for one.</summary>
    public bool Empty
    {
        get => _empty;
        private set
        {
            if (Set(ref _empty, value))
            {
                Raise(nameof(Host));
                Raise(nameof(EmptyFrames));
            }
        }
    }

    public string EmptyTitle { get => _emptyTitle; private set => Set(ref _emptyTitle, value); }

    public string EmptyText { get => _emptyText; private set => Set(ref _emptyText, value); }

    /// <summary>Seven frames waiting for a board.</summary>
    public bool EmptyFrames => Empty && _host == PageHeroes.Bob;

    /// <summary>Who stands on the empty stage; null for a player with games, or the hidden picture loads the image catalogue before the first frame.</summary>
    public string? Host => Empty ? _host : null;

    /// <summary>Opens what the stage shows: the game's page, or the deck's.</summary>
    public RelayCommand Open => Game is { IsDeck: true } ? _main.OpenDeck : _main.OpenMatch;

    public string OpenText => Loc.T(Game is { IsDeck: true } ? "Main.Ct.OpenDeck" : "Main.Home.Stage.Open");

    public string OpenTip => Loc.T(Game is { IsDeck: true } ? "Main.Home.OpenDeckTip" : "Main.Home.Stage.OpenTip");

    /// <summary>
    /// The 3D button shows for a game whose replay file the player can play, as on the match page
    /// (<see cref="MatchViewModel.ShowReplay3D"/>). Without it "Open the game" is the stage's main button.
    /// </summary>
    public bool WatchShown => _main.ReplayPlayer is not null && ReplayPlayerServer.Serves(ReplayShelf.Recent, Game?.Replay);

    /// <summary>"Open the game" as the stage's main button.</summary>
    public bool OpenShown => Game is { CanOpen: true } && !WatchShown;

    /// <summary>The 3D board can be drawn: a pack of the player's own, or the site's downloaded.</summary>
    public bool WatchReady => !_main.ShowReplayPack || _main.ReplayPackReady;

    public string WatchText => WatchReady ? Loc.T("Main.Home.Watch")
        : _main.ReplayPackBusy ? Loc.F("Main.Home.Watch.Preparing", _main.ReplayPackProgress)
        : Loc.T("Main.Home.Watch.Prepare");

    public string WatchTip => Loc.T(WatchReady ? "Main.Home.Watch.Tip" : "Main.Home.Watch.PrepareTip");

    /// <param name="game">The game as shown; null for an empty stage.</param>
    /// <param name="record">Its record, for the picture of its board.</param>
    internal void Show(HomeStage? game, GameRecord? record)
    {
        _record = record;
        Game = game;
        Empty = false;
    }

    internal void ShowEmpty(string title, string text)
    {
        _record = null;
        EmptyTitle = title;
        EmptyText = text;
        Game = null;
        Empty = true;
    }

    internal void RaiseWatch()
    {
        Raise(nameof(WatchShown));
        Raise(nameof(OpenShown));
        Raise(nameof(WatchReady));
        Raise(nameof(WatchText));
        Raise(nameof(WatchTip));
    }

    /// <summary>
    /// The 3D button while the board is not ready: the download starts (unless it is on), and the view opens Settings, Data at
    /// the 3D replay's card, which shows how it goes and why it cannot.
    /// </summary>
    public void PrepareReplay3D()
    {
        if (_main.CanDownloadReplayPack)
        {
            _main.DownloadReplayPack.Execute(null);
        }
    }

    /// <summary>The game for the 3D window, from its first step; null when its file is gone.</summary>
    public async Task<Replay3DViewModel?> Replay3DAsync()
    {
        if (_main.ReplayPlayer is not { } server || Game is not { Replay: { } name } stage)
        {
            return null;
        }

        var language = Loc.Instance.Language;
        var (state, url) = await _main.Background.RunAsync(() =>
        {
            var now = server.State;
            return server.Locate(ReplayShelf.Recent, name) is { } found ? (now, server.UrlFor(found, name, language, 0)) : (now, (Uri?)null);
        }).ConfigureAwait(true);
        if (url is null)
        {
            Diag.Info($"3D replay from a stage: {name} is gone");
            return null;
        }

        if (state == ReplayPlayerState.NoAssets && await server.SiteReachableAsync(fresh: false).ConfigureAwait(true))
        {
            state = ReplayPlayerState.Ready;
        }

        return new Replay3DViewModel(server, name, $"{stage.Name}, {stage.Place}", url, state, _main.Settings.HearthstonePath) { Background = _main.Background };
    }

    /// <summary>The share window of the board; null when the game kept none.</summary>
    public ShareViewModel? BoardShare() => _main.BoardShare(_record);
}
