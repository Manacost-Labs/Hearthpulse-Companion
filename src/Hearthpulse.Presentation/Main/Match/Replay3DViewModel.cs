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
public sealed class Replay3DViewModel : Observable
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

    /// <summary>The page goes in the web view: the pack is there and a web view started.</summary>
    public bool ShowPlayer => _state == ReplayPlayerState.Ready && !_webViewMissing;

    public bool ShowNotice => !ShowPlayer;

    public string NoticeTitle => Loc.T(_webViewMissing && _state == ReplayPlayerState.Ready ? "Replay3D.NoWebView.Title"
        : _state == ReplayPlayerState.NoPlayer ? "Replay3D.NoPlayer.Title"
        : "Replay3D.NoAssets.Title");

    public string NoticeText => _webViewMissing && _state == ReplayPlayerState.Ready ? Loc.T("Replay3D.NoWebView.Text")
        : _state == ReplayPlayerState.NoPlayer ? Loc.T("Replay3D.NoPlayer.Text")
        : Loc.F("Replay3D.NoAssets.Text", ReplayPlayerFolders.DefaultAssets);

    /// <summary>The pack's build command with this computer's folders, for a missing pack; empty otherwise.</summary>
    public string BuildCommand => _state == ReplayPlayerState.NoAssets
        ? ReplayPlayerFolders.BuildCommand(_hearthstone, ReplayPlayerFolders.DefaultAssets)
        : string.Empty;

    public bool ShowBuildCommand => _state == ReplayPlayerState.NoAssets;

    /// <summary>The browser plays only with the pack and the page there, like the window.</summary>
    public bool CanOpenInBrowser => _state == ReplayPlayerState.Ready;

    /// <summary>
    /// The step the page was on when it was let go (the view reads it off the page before its web view goes): the match
    /// page's table takes it up, so "Table" after "3D board" shows the same moment.
    /// </summary>
    internal Action<int>? Left { get; init; }

    /// <summary>The view let the page go on <paramref name="step"/> (the player's <c>data-step</c>).</summary>
    public void ReportStep(int step)
    {
        if (step >= 0)
        {
            Left?.Invoke(step);
        }
    }

    /// <summary>What the last action did ("could not open the browser"), or empty.</summary>
    public string Status { get => _status; private set => Set(ref _status, value); }

    public RelayCommand OpenInBrowser => _openInBrowser ??= new RelayCommand(() =>
        Status = OpenBrowser(Url) ? string.Empty : Loc.T("Replay3D.BrowserFailed"));

    /// <summary>The pack was built or chosen meanwhile: looked for again, and the page loads when it is there.</summary>
    public RelayCommand CheckAgain => _checkAgain ??= new RelayCommand(() => CheckAgainAsync().Forget("3D replay pack check"));

    private async Task CheckAgainAsync()
    {
        var server = _server;
        State = await Background.RunAsync(() => server.State).ConfigureAwait(true);
        Status = _state == ReplayPlayerState.Ready ? string.Empty : Loc.T("Replay3D.StillMissing");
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
    }
}
