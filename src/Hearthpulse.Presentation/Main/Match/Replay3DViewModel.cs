#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay3D;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>
/// The 3D replay's window (<c>docs/replay-3d.md</c>): the player's page in a web view, or a notice in its place when the
/// asset pack is missing or the system has no web view; "Open in browser" either way.
/// </summary>
public sealed partial class Replay3DViewModel : Observable
{
    private readonly ReplayPlayerServer _server;
    private readonly string? _hearthstone;
    private ReplayPlayerState _state;
    private bool _webViewMissing;
    private string _status = string.Empty;
    private RelayCommand? _openInBrowser;
    private RelayCommand? _checkAgain;

    internal Replay3DViewModel(ReplayPlayerServer server, string key, string title, Uri url, ReplayPlayerState state, string? hearthstone)
    {
        _server = server;
        Key = key;
        Title = Loc.F("Replay3D.WindowTitle", title);
        Url = url;
        _state = state;
        _hearthstone = hearthstone;
    }

    /// <summary>Opens the system browser; a test replaces it.</summary>
    internal Func<Uri, bool> OpenBrowser { get; init; } = SystemBrowser.Open;

    /// <summary>Work off the UI thread (the pack is looked for on disk); a test runs it inline.</summary>
    internal BackgroundWork Background { get; init; } = BackgroundWork.Pool;

    /// <summary>The game's window: pressing the button again for it brings this window up instead of a second one.</summary>
    public string Key { get; }

    public string Title { get; }

    /// <summary>The player's page on the local server, at the step the match page was on.</summary>
    public Uri Url { get; }

    /// <summary>
    /// The page's address at the step on the board now (where it was opened before the page told one): a web view made
    /// again (WPF builds its windows again on a theme change) and the browser take the game up there.
    /// </summary>
    public Uri PageUrl => _goTo >= 0 ? ReplayEmbed.WithStep(Url, _goTo) : _step >= 0 ? ReplayEmbed.WithStep(Url, _step) : Url;

    /// <summary>The step on the board now (the one asked for until the page tells it), or the one the page was opened at.</summary>
    public int CurrentStep => _goTo >= 0 ? _goTo : _step >= 0 ? _step : ReplayEmbed.StepOf(Url);

    /// <summary>
    /// The board should show another step (the table's, when "3D board" is chosen again for the same game): the view
    /// sends the page <c>hp-replay-goto</c>, and opens it again at the step when the page does not answer.
    /// </summary>
    public event EventHandler<int>? GoToRequested;

    /// <summary>
    /// Asks the page on screen for <paramref name="step"/>; nothing when it is there already. A page not made yet opens
    /// there (<see cref="PageUrl"/>), until the page tells a step.
    /// </summary>
    public void GoTo(int step)
    {
        _pendingFrame = null;
        Seek(step, force: false);
    }

    private void Seek(int step, bool force)
    {
        if (step >= 0 && (force || step != CurrentStep))
        {
            _goTo = step;
            GoToRequested?.Invoke(this, step);
        }
    }

    public ReplayPlayerState State
    {
        get => _state;
        private set
        {
            if (Set(ref _state, value))
            {
                RaiseNotice();
            }
        }
    }

    /// <summary>Set by the view when no web view could start (no WebView2 runtime, no WebKit): the notice says so.</summary>
    public bool WebViewMissing
    {
        get => _webViewMissing;
        set
        {
            if (Set(ref _webViewMissing, value))
            {
                RaiseNotice();
            }
        }
    }

    /// <summary>
    /// The page goes in the web view: the pack is there, a web view started, and the player has not stopped on an error
    /// (its notice is the app's own, in the page's place: nothing can be drawn over a web view).
    /// </summary>
    public bool ShowPlayer => _state == ReplayPlayerState.Ready && !_webViewMissing && _error is null;

    public bool ShowNotice => !ShowPlayer;

    public string NoticeTitle => _error is { } error ? ErrorTitle(error)
        : Loc.T(_webViewMissing && _state == ReplayPlayerState.Ready ? "Replay3D.NoWebView.Title"
        : _state == ReplayPlayerState.NoPlayer ? "Replay3D.NoPlayer.Title"
        : NotYet ? "Replay3D.NotYet.Title"
        : "Replay3D.NoAssets.Title");

    public string NoticeText => _error is { } error ? ErrorText(error)
        : _webViewMissing && _state == ReplayPlayerState.Ready ? Loc.T("Replay3D.NoWebView.Text")
        : _state == ReplayPlayerState.NoPlayer ? Loc.T("Replay3D.NoPlayer.Text")
        : NotYet ? Loc.F("Replay3D.NotYet.Text", ReplayPlayerFolders.DefaultAssets)
        : Loc.F("Replay3D.NoAssets.Text", ReplayPlayerFolders.DefaultAssets);

    /// <summary>No pack of the player's own and the site has not published its pack yet: the board comes later.</summary>
    private bool NotYet => _state == ReplayPlayerState.NoAssets && _server.SiteNotPublished;

    /// <summary>The pack's build command with this computer's folders, for a missing pack; empty otherwise.</summary>
    public string BuildCommand => ShowBuildCommand
        ? ReplayPlayerFolders.BuildCommand(_hearthstone, ReplayPlayerFolders.DefaultAssets)
        : string.Empty;

    public bool ShowBuildCommand => _state == ReplayPlayerState.NoAssets && _error is null;

    /// <summary>The browser plays only with the pack and the page there, like the window.</summary>
    public bool CanOpenInBrowser => _state == ReplayPlayerState.Ready;

    /// <summary>
    /// The step the page was on when it was let go (the view reads it off the page before its web view goes): the match
    /// page's table takes it up, so "Table" after "3D board" shows the same moment.
    /// </summary>
    internal Action<int>? Left { get; init; }

    /// <summary>The view let the page go on <paramref name="step"/> (the player's <c>data-step</c>); -1: the last step it told.</summary>
    public void ReportStep(int step)
    {
        step = step >= 0 ? step : _step;
        if (step >= 0)
        {
            Left?.Invoke(step);
        }
    }

    private int _step = -1;
    private int _goTo = -1;
    private int _turn;

    /// <summary>The step on the board now (from 0), as the page tells it (<c>hp-replay-step</c>); -1 before the first.</summary>
    public int Step { get => _step; private set => Set(ref _step, value); }

    /// <summary>The game's turn of <see cref="Step"/>: 0 for the start and the mulligan.</summary>
    public int Turn { get => _turn; private set => Set(ref _turn, value); }

    /// <summary>What the last action did ("could not open the browser"), or empty.</summary>
    public string Status { get => _status; private set => Set(ref _status, value); }

    public RelayCommand OpenInBrowser => _openInBrowser ??= new RelayCommand(() =>
        Status = OpenBrowser(PageUrl) ? string.Empty : Loc.T("Replay3D.BrowserFailed"));

    /// <summary>The pack was built or chosen meanwhile: looked for again, and the page loads when it is there.</summary>
    public RelayCommand CheckAgain => _checkAgain ??= new RelayCommand(() => CheckAgainAsync().Forget("3D replay pack check"));

    private async Task CheckAgainAsync()
    {
        var server = _server;
        var state = await Background.RunAsync(() => server.State).ConfigureAwait(true);
        // No pack of the player's own: the site's, asked again now.
        State = state == ReplayPlayerState.NoAssets && await server.SiteReachableAsync(fresh: true).ConfigureAwait(true)
            ? ReplayPlayerState.Ready
            : state;
        // The site's answer may have changed (no pack yet ↔ out of reach) while the state stayed.
        RaiseNotice();
        Status = _state == ReplayPlayerState.Ready ? string.Empty : Loc.T(NotYet ? "Replay3D.StillNotYet" : "Replay3D.StillMissing");
    }

    private void RaiseNotice()
    {
        Raise(nameof(ShowPlayer));
        Raise(nameof(ShowNotice));
        Raise(nameof(NoticeTitle));
        Raise(nameof(NoticeText));
        Raise(nameof(BuildCommand));
        Raise(nameof(ShowBuildCommand));
        Raise(nameof(CanOpenInBrowser));
        Raise(nameof(ShowError));
        Raise(nameof(ShowRedownload));
        Raise(nameof(ShowCardTip));
        Raise(nameof(IsLoadingPack));
    }
}
