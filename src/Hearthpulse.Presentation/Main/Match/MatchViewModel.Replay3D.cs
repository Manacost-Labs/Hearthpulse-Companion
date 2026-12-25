#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Replay3D;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>
/// "3D replay" in the match page's header (<c>docs/replay-3d.md</c>): the game's file played by the Prometeusz
/// player in a window of its own, at the step on screen. The steps are the same: the player folds a Battlegrounds file
/// as <see cref="BattlegroundsMatchReplay"/> and a Constructed one as <see cref="MatchReplay"/> does.
/// </summary>
public sealed partial class MatchViewModel
{
    private ReplayShelf _replay3DShelf;
    private string? _replay3DName;

    /// <summary>
    /// The button shows for a game the player can play (a Constructed replay or a Battlegrounds step-by-step one) whose
    /// file is the player's own (Recent or Saved; an imported file is not served), in an app built with the player.
    /// </summary>
    public bool ShowReplay3D => HasPlayer && _owner.ReplayPlayer is not null && ReplayPlayerServer.Serves(_replay3DShelf, _replay3DName);

    public string Replay3DTip => Loc.T("Replay3D.OpenTip");

    /// <summary>The opened game's file for the button (no disk read: where it is now is looked up on the click).</summary>
    internal void SetReplay3D(ReplayShelf shelf, string? fileName)
    {
        if (_replay3DFallback == ReplayPageError.ReplayUnsupported && _replay3DName != fileName)
        {
            _replay3DOffline = false;
            _replay3DFallback = null;
        }

        _replay3DShelf = shelf;
        _replay3DName = fileName;
        Raise(nameof(ShowReplay3D));
        Raise(nameof(Replay3DTip));
        Raise(nameof(Replay3DOfflineText));
        Raise(nameof(Replay3DPendingText));
        RaiseInline3D();
        // The next game opens as the last one was shown: on the 3D board when it was, at this game's step.
        LoadInline3D(fresh: false);
    }

    private bool _prefer3D;
    private bool _replay3DOffline;
    private Replay3DViewModel? _inline3D;
    private int _inline3DLoad;
    private RelayCommand? _retryReplay3D;

    /// <summary>
    /// The Replay tab's "3D board" (owner 17.12: the replay right in the client): the player's page in place of the
    /// table of steps, on the match page itself. The choice stays for the next game opened; the window stays for a
    /// second screen. Off while the board cannot load (<see cref="Replay3DOffline"/>): the table stays, and choosing the
    /// board again asks the site again.
    /// </summary>
    public bool Replay3DInline
    {
        get => _prefer3D && ShowReplay3D && !_replay3DOffline;
        set
        {
            if (value && !ShowReplay3D)
            {
                return;
            }

            if (value && _replay3DOffline)
            {
                RetryInline3D();
                return;
            }

            if (_prefer3D == value)
            {
                return;
            }

            // Step sync: the table takes up the board's step, the board the table's (the page stays open meanwhile), each
            // through the board's turn list when the player tells one (its steps may not be the table's one for one).
            if (!value && Inline3D is { Step: >= 0 } board)
            {
                Frame = TableStep(board.Step);
            }

            _prefer3D = value;
            RaiseInline3D();
            LoadInline3D(fresh: false);
            if (value && Inline3D is { } page)
            {
                page.GoToTableFrame(Frame, BoardStep(Frame));
            }
        }
    }

    /// <summary>The "Table" segment: the other side of <see cref="Replay3DInline"/>.</summary>
    public bool Replay2DInline { get => !Replay3DInline; set => Replay3DInline = !value; }

    /// <summary>
    /// The board's page in the Replay tab: only once it can play. Until then (the pack asked from the site) and when it
    /// cannot, the table of steps stays, so the tab is never a blank pane or a pane holding only a notice.
    /// </summary>
    public bool ShowInline3D => Replay3DInline && Inline3D is not null;

    /// <summary>The table of steps (the 2D player and its tables) on the Replay tab: not while the 3D board is there.</summary>
    public bool ShowReplay2D => !ShowInline3D;

    /// <summary>The board was chosen and its page is being made ready (the site's pack asked): a short line by the switch.</summary>
    public bool Replay3DPending => Replay3DInline && Inline3D is null;

    /// <summary>
    /// The board was chosen but cannot load: no pack on disk and hearthpulse.net cannot be reached (offline, or the site
    /// has no pack). The switch shows a short line and "Retry"; the table stays.
    /// </summary>
    public bool Replay3DOffline => _prefer3D && ShowReplay3D && _replay3DOffline;

    /// <summary>
    /// Why the table stands in for the board: the site out of reach, the site without its pack yet (the board comes
    /// later), or the player's own "cannot" (a replay it does not read, no WebGL).
    /// </summary>
    public string Replay3DOfflineText => Loc.T(_replay3DFallback switch
    {
        ReplayPageError.ReplayUnsupported => "Replay3D.Unsupported",
        ReplayPageError.WebGl => "Replay3D.NoWebGl",
        _ when _owner.ReplayPlayer?.SiteNotPublished == true => "Replay3D.NotYet",
        _ => "Replay3D.Offline",
    });

    public string Replay3DPendingText => Loc.T("Replay3D.Loading");

    /// <summary>Asks the site again at once and opens the board when it answers.</summary>
    public RelayCommand RetryReplay3D => _retryReplay3D ??= new RelayCommand(RetryInline3D);

    /// <summary>
    /// The page in the Replay tab, at the step on screen when the board was chosen. It stays open while "Table" is shown
    /// for the same game (switching back shows it at once, at the table's step) and goes with the game.
    /// </summary>
    public Replay3DViewModel? Inline3D
    {
        get => _inline3D;
        private set
        {
            var old = _inline3D;
            if (Set(ref _inline3D, value))
            {
                if (old is not null)
                {
                    old.PropertyChanged -= OnInline3DChanged;
                }

                if (value is not null)
                {
                    value.PropertyChanged += OnInline3DChanged;
                }

                RaiseInline3D();
            }
        }
    }

    /// <summary>
    /// "Open in a window" from the board: the table here at the board's step, and the page let go (one board drawing at a
    /// time); the window opens at that step.
    /// </summary>
    public void MoveInline3DToWindow()
    {
        Replay3DInline = false;
        ++_inline3DLoad;
        Inline3D = null;
    }

    private void RetryInline3D()
    {
        _prefer3D = true;
        _replay3DOffline = false;
        _replay3DFallback = null;
        Raise(nameof(Replay3DOfflineText));
        RaiseInline3D();
        LoadInline3D(fresh: true);
    }

    /// <summary>
    /// Opens the game on screen on the board, or lets the page go (its web view and its GPU work with it) when it is
    /// another game's or the board cannot be shown; on "Table" the page of this game stays.
    /// </summary>
    private void LoadInline3D(bool fresh)
    {
        var load = ++_inline3DLoad;
        var same = Inline3D is { } shown && string.Equals(shown.Key, _replay3DName, StringComparison.Ordinal) && ShowReplay3D;
        if (!Replay3DInline)
        {
            if (!same || _replay3DOffline)
            {
                Inline3D = null;
            }

            return;
        }

        if (same)
        {
            return;
        }

        Inline3D = null;
        LoadInline3DAsync(load, fresh).Forget("3D replay in the match page");
    }

    private async Task LoadInline3DAsync(int load, bool fresh)
    {
        var name = _replay3DName;
        // Back on the table at the board's step, when it is still this game.
        var replay = await Replay3DAsync(step =>
        {
            if (string.Equals(_replay3DName, name, StringComparison.Ordinal))
            {
                Frame = TableStep(step);
            }
        }, fresh).ConfigureAwait(true);
        if (load != _inline3DLoad || !Replay3DInline)
        {
            return;
        }

        if (replay is { State: not ReplayPlayerState.Ready })
        {
            // No pack on disk and none from the site: the table stays, the switch says why.
            _replay3DOffline = true;
            Inline3D = null;
            Raise(nameof(Replay3DOfflineText));
            RaiseInline3D();
            return;
        }

        Inline3D = replay;
    }

    private void RaiseInline3D()
    {
        Raise(nameof(Replay3DInline));
        Raise(nameof(Replay2DInline));
        Raise(nameof(ShowInline3D));
        Raise(nameof(ShowReplay2D));
        Raise(nameof(ShowSide));
        Raise(nameof(Replay3DPending));
        Raise(nameof(Replay3DOffline));
        RaiseWatch3D();
        RaiseBoardPage();
        MoveFightBadge();
    }

    /// <summary>
    /// The window to open for the game on screen, at the step on screen; null when it cannot play (the file went). The
    /// view opens it, or brings up the one already open for this game (<see cref="Replay3DViewModel.Key"/>).
    /// </summary>
    public Task<Replay3DViewModel?> Replay3DAsync() => Replay3DAsync(null, fresh: false);

    private async Task<Replay3DViewModel?> Replay3DAsync(Action<int>? left, bool fresh)
    {
        if (_owner.ReplayPlayer is not { } server || _replay3DName is not { } name || Header is not { } header)
        {
            return null;
        }

        var shelf = _replay3DShelf;
        var frame = Frame;
        var step = BoardStep(frame);
        var language = Loc.Instance.Language;
        var (state, url) = await _owner.Background.RunAsync(() =>
        {
            var now = server.State;
            return server.Locate(shelf, name) is { } found ? (now, server.UrlFor(found, name, language, step)) : (now, (Uri?)null);
        }).ConfigureAwait(true);
        if (url is null)
        {
            Diag.Info($"3D replay: {shelf}/{name} is gone");
            return null;
        }

        // No pack of the player's own: the site's, when it answers.
        if (state == ReplayPlayerState.NoAssets && await server.SiteReachableAsync(fresh).ConfigureAwait(true))
        {
            state = ReplayPlayerState.Ready;
        }

        // The table stays interactive during the pack check. A round selected meanwhile takes precedence.
        if (left is not null && _replay3DName == name && Frame != frame)
        {
            frame = Frame;
            url = ReplayEmbed.WithStep(url, BoardStep(frame));
        }

        var turns = TableTurns();
        var frames = _page?.FrameCount ?? 0;
        return new Replay3DViewModel(server, name, TitleOf(header), url, state, _owner.Settings.HearthstonePath)
        {
            Background = _owner.Background,
            Left = left,
            // Opened before the board's steps were known (the step taken as it is): the same moment once they are.
            StepOnReady = (ready, latest) => ReplayBoardMap.ToBoard(latest ?? frame, ready, turns, frames),
        };
    }

    /// <summary>The heroes and the mode: "Rogue vs Mage · Ranked · Standard · …", or the Battlegrounds title.</summary>
    private string TitleOf(MatchHeader header) => IsBattlegrounds
        ? header.Title
        : string.Join(" · ", new[] { Loc.F("Replay3D.Versus", header.Local.Hero, header.Opponent.Hero), header.Subtitle }.Where(s => s.Length > 0));
}
