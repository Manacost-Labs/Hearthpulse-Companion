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
        if (step >= 0 && step != CurrentStep)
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

    /// <summary>The view let the page go on <paramref name="step"/> (the player's <c>data-step</c>); -1: the last step it told.</summary>
    public void ReportStep(int step)
    {
        step = step >= 0 ? step : _step;
        if (step >= 0)
        {
            Left?.Invoke(step);
        }
    }

    // The player's steps and turns are a few hundred; past these a message is not the player's.
    private const int MaxStep = 1_000_000;
    private const int MaxTurn = 10_000;
    private int _step = -1;
    private int _goTo = -1;
    private int _turn;

    /// <summary>The step on the board now (from 0), as the page tells it (<c>hp-replay-step</c>); -1 before the first.</summary>
    public int Step { get => _step; private set => Set(ref _step, value); }

    /// <summary>The game's turn of <see cref="Step"/>: 0 for the start and the mulligan.</summary>
    public int Turn { get => _turn; private set => Set(ref _turn, value); }

    /// <summary>
    /// The page's message (JSON of <c>{ type: 'hp-replay-step', step, turn }</c>, docs/replay-3d.md "Steps"): the step
    /// and turn on the board. Anything else, or numbers out of range, is ignored; false then.
    /// </summary>
    public bool ReadPageMessage(string? json)
    {
        if (string.IsNullOrEmpty(json) || json.Length > 256)
        {
            return false;
        }

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            // Avalonia's bridge hands over the JSON text, which a web view may pass on as a JSON string of it.
            if (root.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                var inner = root.GetString();
                return !string.Equals(inner, json, StringComparison.Ordinal) && inner is not null && inner.StartsWith('{') && ReadPageMessage(inner);
            }

            if (root.ValueKind != System.Text.Json.JsonValueKind.Object
                || !root.TryGetProperty("type", out var type) || type.ValueKind != System.Text.Json.JsonValueKind.String
                || type.GetString() != "hp-replay-step"
                || !IntOf(root, "step", MaxStep, out var step) || !IntOf(root, "turn", MaxTurn, out var turn))
            {
                return false;
            }

            _goTo = -1;
            Step = step;
            Turn = turn;
            return true;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }

    /// <summary>A whole number from 0 to <paramref name="max"/> under <paramref name="name"/>; a string or a fraction is not.</summary>
    private static bool IntOf(System.Text.Json.JsonElement root, string name, int max, out int value)
    {
        value = 0;
        return root.TryGetProperty(name, out var element) && element.ValueKind == System.Text.Json.JsonValueKind.Number
            && element.TryGetInt32(out value) && value >= 0 && value <= max;
    }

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
