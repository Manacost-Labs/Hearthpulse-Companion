using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Replay3D;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Match;

/// <summary>
/// The 3D replay's page (<c>docs/replay-3d.md</c>), as WPF's: the player in the system web view
/// (<see cref="NativeWebView"/>: WebView2 on Windows with its profile in the app's cache, WebKit on macOS and Linux) for
/// its <see cref="Replay3DViewModel"/> (the DataContext), in its own window or in the match page (<see cref="Inline"/>:
/// 16:9 at the page's width, with a "window" button). No web view: the notice says so and offers the browser. A new model
/// replaces the page; none lets it go, with its GPU work. The page is the player's <c>embed=app</c> in the theme's colours
/// ("In the app's colours"): the theme goes with the address and again on load and on every theme change, a step to show
/// as <c>hp-replay-goto</c>, both through the player's <c>window.hpReplay.message</c> (the control has no channel of its
/// own to the page); a player without them is opened again at the step. The web view keeps every key: a script hands
/// the app's own (Esc, Alt+Left, Ctrl+Tab) back to it.
/// </summary>
public partial class ReplayPlayerView : UserControl
{
    // The page's height outside its board and the board area's side margins as last measured: the next page starts so.
    private static double _lastChrome = ReplayEmbed.DefaultChrome;
    private static double _lastSides;

    // The page's chrome read again after a change until it holds: this many reads at most, this far apart.
    private const int MeasureRounds = 6;
    private const int MeasureSettle = 400;
    private static readonly int[] MeasureLater = [1500, 4000];

    private Replay3DViewModel? _model;
    private NativeWebView? _web;
    private bool _inline;
    private bool _navigated;
    private int _pendingGoTo = -1;
    private int _goTo;
    private int _generation;
    private bool _measuring;
    private double _measuredAt = -1;

    public ReplayPlayerView()
    {
        InitializeComponent();
        SetUpCardTip();
        DataContextChanged += (_, _) => Attach(DataContext as Replay3DViewModel);
        AttachedToVisualTree += (_, _) =>
        {
            ThemeEngine.Applied -= OnThemeApplied;
            ThemeEngine.Applied += OnThemeApplied;
            ShowPage();
        };
        DetachedFromVisualTree += (_, _) => ThemeEngine.Applied -= OnThemeApplied;
    }

    /// <summary>
    /// In the match page: at the page's width and as tall as the board at 16:9 across it with the page's own bar under
    /// it (no strips at its sides or above it); the window and the browser are on the switch row.
    /// </summary>
    public bool Inline
    {
        get => _inline;
        set
        {
            _inline = value;
            TopBar.IsVisible = !value;
            InvalidateMeasure();
        }
    }

    /// <summary>The web view on screen (null before the page or without one), for the render check.</summary>
    internal NativeWebView? Web => _web;

    /// <summary>"Open in a window" was pressed in the match page: the page there takes the game from this step.</summary>
    public event EventHandler<int>? WindowRequested;

    /// <summary>Lets the page go (the window closed): the step it was on goes back to its model.</summary>
    public void Release() => Attach(null);

    /// <summary>"Open in a window" on the match page's switch row: the window takes the game from the board's step.</summary>
    public void RequestWindow() => OpenWindowAsync().Forget("3D replay window from the match page");

    /// <summary>Keyboard focus into the page, so the arrows step the board (the view shows on the Replay tab).</summary>
    public void FocusPage()
    {
        if (_web is { IsEffectivelyVisible: true } web)
        {
            web.Focus();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        if (!_inline || double.IsInfinity(availableSize.Width))
        {
            return size;
        }

        return new Size(availableSize.Width, ReplayEmbed.InlineHeight(availableSize.Width, _lastChrome, _lastSides));
    }

    /// <summary>The active theme's colours and corners for the page, from its resources (null outside the app).</summary>
    internal static ReplayPlayerTheme? ThemeOf(Control at)
    {
        string? Css(string key) => at.TryFindResource(key, at.ActualThemeVariant, out var value)
            ? value switch
            {
                Color c => ReplayPlayerTheme.Css(c.A, c.R, c.G, c.B),
                ISolidColorBrush b => ReplayPlayerTheme.Css(b.Color.A, b.Color.R, b.Color.G, b.Color.B),
                _ => null,
            }
            : null;

        if (Css("BgColor") is not { } bg || Css("SurfaceColor") is not { } surface || Css("BorderColor") is not { } border
            || Css("TextColor") is not { } text || Css("MutedColor") is not { } muted || Css("AccentColor") is not { } accent
            || Css("OnAccent") is not { } onAccent)
        {
            return null;
        }

        // The look's corners (Settings → Appearance) are classes on the window; the token says what they are.
        var radius = ThemeEngine.Look.Token("RadiusMedium")
            ?? (at.TryFindResource("RadiusMedium", at.ActualThemeVariant, out var corner) && corner is CornerRadius r ? r.TopLeft : 0);
        return new ReplayPlayerTheme(bg, surface, border, text, muted, accent, onAccent, ReplayPlayerTheme.RadiusOf(radius));
    }

    /// <summary>The page area's colour until the page draws: the theme's background.</summary>
    private IBrush PageBackground() =>
        this.TryFindResource("BgColor", ActualThemeVariant, out var value) && value is Color c ? new SolidColorBrush(c) : Brushes.Black;

    private void Attach(Replay3DViewModel? model)
    {
        if (ReferenceEquals(model, _model))
        {
            return;
        }

        if (_model is { } old)
        {
            old.PropertyChanged -= OnModelChanged;
            old.GoToRequested -= OnGoToRequested;
            LetGo(old);
        }

        _model = model;
        if (model is not null)
        {
            model.PropertyChanged += OnModelChanged;
            model.GoToRequested += OnGoToRequested;
            ShowPage();
        }

        UpdateCardTip();
    }

    /// <summary>The page goes: the step it was on is read off it first (the table takes it up), then the web view goes.</summary>
    private void LetGo(Replay3DViewModel model)
    {
        _generation++;
        _navigated = false;
        _pendingGoTo = -1;
        var web = _web;
        _web = null;
        WebHost.Content = null;
        if (web is null)
        {
            return;
        }

        web.PropertyChanged -= OnWebChanged;
        LetGoAsync(model, web).Forget("3D replay page");
    }

    private static async Task LetGoAsync(Replay3DViewModel model, NativeWebView web)
    {
        model.ReportStep(await StepOfAsync(web).ConfigureAwait(true));
    }

    /// <summary>The player's step (<c>.hp-player</c>'s <c>data-step</c>); -1 when the page has none yet.</summary>
    internal static async Task<int> StepOfAsync(NativeWebView web)
    {
        try
        {
            var json = await web.InvokeScript("document.querySelector('.hp-player')?.dataset.step ?? ''").ConfigureAwait(true);
            var text = (json ?? string.Empty).Trim('"');
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var step) ? step : -1;
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException or ObjectDisposedException or NotSupportedException)
        {
            return -1;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Replay3DViewModel.ShowPlayer))
        {
            // The player stopped on an error: its notice in the page's place. "Check again" found the pack, or "Retry":
            // the page loads now.
            if (_model is { ShowPlayer: false } stopped && _web is not null)
            {
                LetGo(stopped);
            }

            ShowPage();
            UpdateCardTip();
        }
        else if (e.PropertyName is nameof(Replay3DViewModel.ShowCardTip) or nameof(Replay3DViewModel.CardTipOnRight)
                 or nameof(Replay3DViewModel.CardTipBattlegrounds))
        {
            UpdateCardTip();
        }
        else if (e.PropertyName == nameof(Replay3DViewModel.Step) && _inline)
        {
            // The player is on the page: its bar's height is known now, and read again on each step and a moment after
            // the first (the bar comes in after the board's first step).
            if (_measuredAt < 0)
            {
                MeasureLaterAsync(_generation).Forget("3D replay page size");
            }

            MeasureChrome();
        }
    }

    /// <summary>The theme or the look changed in place: the page takes the new colours.</summary>
    private void OnThemeApplied(object? sender, EventArgs e)
    {
        if (_web is { } web)
        {
            web.Background = PageBackground();
        }

        SendTheme();
    }

    private void SendTheme()
    {
        if (_navigated && ThemeOf(this) is { } theme)
        {
            Post(ReplayEmbed.ThemeMessage(theme));
        }
    }

    /// <summary>A message to the page through the player's <c>window.hpReplay.message</c>; an older player has none.</summary>
    private void Post(string json)
    {
        if (_web is { } web)
        {
            RunAsync(web, ReplayEmbed.MessageScript(json)).Forget("3D replay message");
        }
    }

    private static async Task<string?> RunAsync(NativeWebView web, string script)
    {
        try
        {
            return await web.InvokeScript(script).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException or ObjectDisposedException or NotSupportedException)
        {
            Diag.Info($"3D replay: script not run ({ex.Message})");
            return null;
        }
    }

    /// <summary>
    /// The board should show another step: the page is sent <c>hp-replay-goto</c> (once loaded); when it has not gone
    /// there a moment after it plays (an older player), it is opened again at the step.
    /// </summary>
    private void OnGoToRequested(object? sender, int step)
    {
        if (_web is null)
        {
            // No page yet: it opens at the model's step.
            return;
        }

        if (!_navigated)
        {
            _pendingGoTo = step;
            return;
        }

        GoToAsync(step).Forget("3D replay step");
    }

    private async Task GoToAsync(int step)
    {
        var generation = _generation;
        var ask = ++_goTo;
        Post(ReplayEmbed.GoToMessage(step));
        for (var waited = 0; waited < 15_000; waited += 250)
        {
            await Task.Delay(250).ConfigureAwait(true);
            if (generation != _generation || ask != _goTo || _model is not { } model || model.Step == step)
            {
                return;
            }

            if (model.Step >= 0 && waited >= 1_500)
            {
                break;
            }
        }

        if (generation == _generation && ask == _goTo && _model is { } shown && _web is { } web)
        {
            Diag.Info($"3D replay: the page did not go to step {step}; opened again there");
            _navigated = false;
            _measuredAt = -1;
            web.Source = ReplayEmbed.Embedded(ReplayEmbed.WithStep(shown.Url, step), ThemeOf(this));
        }
    }

    /// <summary>
    /// The page's own bar under the board and the board area's side margins (the player measures them itself), so the
    /// view is as tall as the board at 16:9 across the page and its bar: no strips. Again when the width changes.
    /// </summary>
    private void MeasureChrome() => MeasureChromeAsync().Forget("3D replay page size");

    private async Task MeasureLaterAsync(int generation)
    {
        foreach (var wait in MeasureLater)
        {
            await Task.Delay(wait).ConfigureAwait(true);
            if (generation != _generation)
            {
                return;
            }

            await MeasureChromeAsync().ConfigureAwait(true);
        }
    }

    private async Task MeasureChromeAsync()
    {
        if (_measuring || !_inline || _web is not { } web || web.Bounds.Width <= 0)
        {
            return;
        }

        _measuring = true;
        try
        {
            // The page lays itself out again after the view takes the new size (a page measured mid-resize reads the old
            // one): a read is taken only from a page at the view's size, and measured again a moment later until two
            // such reads agree and the view's height is theirs, a few times at most.
            PageChrome? last = null;
            for (var round = 0; round < MeasureRounds && ReferenceEquals(web, _web) && web.Bounds.Width > 0; round++)
            {
                var width = web.Bounds.Width;
                var height = web.Bounds.Height;
                if (ReplayEmbed.ChromeOf(await RunAsync(web, ReplayEmbed.ChromeScript).ConfigureAwait(true)) is not { } measured)
                {
                    return;
                }

                if (measured.Fits(width, height))
                {
                    if (Take(measured, width) && measured == last)
                    {
                        return;
                    }

                    last = measured;
                }

                await Task.Delay(MeasureSettle).ConfigureAwait(true);
            }
        }
        finally
        {
            _measuring = false;
        }
    }

    /// <summary>
    /// What <see cref="ReplayEmbed.ChromeScript"/> returned on a page <paramref name="width"/> wide: the view takes the
    /// page's bar and side margins (and the render check, whose headless app has no web view, gives it the page's own).
    /// True when the view is sized again for it.
    /// </summary>
    internal bool TakeChrome(string? result, double width) => ReplayEmbed.ChromeOf(result) is { } measured && !Take(measured, width);

    /// <summary>The view takes <paramref name="measured"/>; true when its height is already that, else it is sized again.</summary>
    private bool Take(PageChrome measured, double width)
    {
        _measuredAt = width;
        _lastChrome = measured.Chrome;
        _lastSides = measured.Sides(width);
        // Against this view's own height: the numbers are shared with the other views (the window's, a page made again),
        // so they may be the same as last read while this view was sized with older ones.
        if (Math.Abs(ReplayEmbed.InlineHeight(Bounds.Width, _lastChrome, _lastSides) - Bounds.Height) < 1)
        {
            return true;
        }

        InvalidateMeasure();
        return false;
    }

    /// <summary>An app key the page handed back (<see cref="ReplayEmbed.HostKeysScript"/>): Esc and Alt+Left go back, Ctrl+Tab moves on.</summary>
    private void OnHostKey(string key)
    {
        switch (key)
        {
            case "Escape":
                RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Escape, KeyModifiers = KeyModifiers.None, Source = this });
                break;
            case "AltLeft":
                RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Left, KeyModifiers = KeyModifiers.Alt, Source = this });
                break;
            case "CtrlTab" or "CtrlShiftTab":
                // From the page's place in the app's order (Avalonia's focus is on the web view's host).
                _web?.Focus();
                TopLevel.GetTopLevel(this)?.FocusManager?.TryMoveFocus(key == "CtrlTab" ? NavigationDirection.Next : NavigationDirection.Previous);
                break;
        }
    }

    private async Task OpenWindowAsync()
    {
        var step = _web is { } web ? await StepOfAsync(web).ConfigureAwait(true) : -1;
        WindowRequested?.Invoke(this, step);
    }

    private void ShowPage()
    {
        if (_web is not null || _model is not { ShowPlayer: true } model || VisualRoot is null)
        {
            return;
        }

        try
        {
            var web = new NativeWebView { Background = PageBackground() };
            var generation = ++_generation;
            _navigated = false;
            _measuredAt = -1;
            web.EnvironmentRequested += OnEnvironmentRequested;
            web.NewWindowRequested += OnNewWindowRequested;
            web.PropertyChanged += OnWebChanged;
            // The page tells each step on the board (hp-replay-step) and hands back the app's keys; only the app's own
            // server is heard.
            web.WebMessageReceived += (_, e) =>
            {
                if (!ReferenceEquals(web, _web) || !IsOurs(web.Source, model.Url))
                {
                    return;
                }

                if (ReplayEmbed.HostKeyOf(e.Body) is { } key)
                {
                    OnHostKey(key);
                }
                else
                {
                    model.ReadPageMessage(e.Body);
                }
            };
            web.NavigationCompleted += (_, e) =>
            {
                if (generation != _generation || !e.IsSuccess)
                {
                    return;
                }

                // The player's script has run: the app's keys handed back, the theme again (it came with the address
                // too), a step asked meanwhile.
                _navigated = true;
                RunAsync(web, ReplayEmbed.HostKeysScript).Forget("3D replay keys");
                SendTheme();
                if (_pendingGoTo >= 0)
                {
                    var step = _pendingGoTo;
                    _pendingGoTo = -1;
                    GoToAsync(step).Forget("3D replay step");
                }

                MeasureChrome();
            };
            web.SizeChanged += (_, e) =>
            {
                if (_measuredAt >= 0 && Math.Abs(e.NewSize.Width - _measuredAt) >= 1)
                {
                    Dispatcher.UIThread.Post(MeasureChrome);
                }
            };
            _web = web;
            WebHost.Content = web;
            web.Source = ReplayEmbed.Embedded(model.PageUrl, ThemeOf(this));
            CheckAdapter(web);
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
        {
            Diag.Error("3D replay: the web view did not start", ex);
            NoWebView();
        }
    }

    /// <summary>WebView2's profile in the app's cache (<c>cache/webview2</c>), not next to the exe; WebKit keeps its defaults.</summary>
    private static void OnEnvironmentRequested(object? sender, WebViewEnvironmentRequestedEventArgs e)
    {
        e.EnableDevTools = false;
        if (e is WindowsWebView2EnvironmentRequestedEventArgs windows)
        {
            windows.UserDataFolder = PlayerWebProfile.Folder;
            windows.AdditionalBrowserArguments = PlayerWebProfile.BrowserArguments;
        }
    }

    /// <summary>A link in the page opens in the browser, not in a second web view window.</summary>
    private static void OnNewWindowRequested(object? sender, WebViewNewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        if (e.Request is { } link && (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp))
        {
            SystemBrowser.Open(link);
        }
    }

    private void OnWebChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == NativeWebView.AdapterInfoProperty && sender is NativeWebView web && ReferenceEquals(web, _web))
        {
            CheckAdapter(web);
        }
    }

    /// <summary>The system has no web view the control can use (no WebView2 runtime, no WebKitGTK): the notice instead.</summary>
    private void CheckAdapter(NativeWebView web)
    {
        if (web.AdapterInfo is DetailedWebViewAdapterInfo { IsSupported: false } or DetailedWebViewAdapterInfo { IsInstalled: false })
        {
            var reason = (web.AdapterInfo as DetailedWebViewAdapterInfo)?.UnavailableReason;
            Diag.Info($"3D replay: no web view ({reason})");
            NoWebView();
        }
    }

    /// <summary>The web view is on the player's page itself: same scheme, host and port as its address.</summary>
    internal static bool IsOurs(Uri? source, Uri page) =>
        source is { IsAbsoluteUri: true }
        && Uri.Compare(source, page, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;

    private void NoWebView()
    {
        if (_web is { } web)
        {
            web.PropertyChanged -= OnWebChanged;
        }

        WebHost.Content = null;
        _web = null;
        if (_model is { } model)
        {
            model.WebViewMissing = true;
        }
    }
}
