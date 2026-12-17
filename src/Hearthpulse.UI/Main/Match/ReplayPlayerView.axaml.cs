using System.ComponentModel;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform;
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;

namespace Hearthpulse.UI.Main.Match;

/// <summary>
/// The 3D replay's page (<c>docs/replay-3d.md</c>), as WPF's: the player in the system web view
/// (<see cref="NativeWebView"/>: WebView2 on Windows with its profile in the app's cache, WebKit on macOS and Linux) for
/// its <see cref="Replay3DViewModel"/> (the DataContext), in its own window or in the match page (<see cref="Inline"/>:
/// 16:9 at the page's width, with a "window" button). No web view: the notice says so and offers the browser. A new model
/// replaces the page; none lets it go, with its GPU work.
/// </summary>
public partial class ReplayPlayerView : UserControl
{
    // The player's frame is 16:9; the bar above it (status, window, browser) and the least it is shown at.
    private const double BarHeight = 40;
    private const double MinPageHeight = 360;

    private Replay3DViewModel? _model;
    private NativeWebView? _web;
    private bool _inline;

    public ReplayPlayerView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach(DataContext as Replay3DViewModel);
        AttachedToVisualTree += (_, _) => ShowPage();
    }

    /// <summary>In the match page: 16:9 at the page's width, with a "window" button.</summary>
    public bool Inline
    {
        get => _inline;
        set
        {
            _inline = value;
            WindowCorner.IsVisible = value;
            InvalidateMeasure();
        }
    }

    /// <summary>The web view on screen (null before the page or without one), for the render check.</summary>
    internal NativeWebView? Web => _web;

    /// <summary>"Open in a window" was pressed in the match page: the page there takes the game from this step.</summary>
    public event EventHandler<int>? WindowRequested;

    /// <summary>Lets the page go (the window closed): the step it was on goes back to its model.</summary>
    public void Release() => Attach(null);

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        if (!_inline || double.IsInfinity(availableSize.Width))
        {
            return size;
        }

        return new Size(availableSize.Width, Math.Max(MinPageHeight, availableSize.Width * 9 / 16) + BarHeight);
    }

    private void Attach(Replay3DViewModel? model)
    {
        if (ReferenceEquals(model, _model))
        {
            return;
        }

        if (_model is { } old)
        {
            old.PropertyChanged -= OnModelChanged;
            LetGo(old);
        }

        _model = model;
        if (model is not null)
        {
            model.PropertyChanged += OnModelChanged;
            ShowPage();
        }
    }

    /// <summary>The page goes: the step it was on is read off it first (the table takes it up), then the web view goes.</summary>
    private void LetGo(Replay3DViewModel model)
    {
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
            // "Check again" found the pack: the page loads now.
            ShowPage();
        }
    }

    private void OnOpenWindow(object? sender, RoutedEventArgs e) => OpenWindowAsync().Forget("3D replay window from the match page");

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
            var web = new NativeWebView { Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x0D, 0x12)) };
            web.EnvironmentRequested += OnEnvironmentRequested;
            web.NewWindowRequested += OnNewWindowRequested;
            web.PropertyChanged += OnWebChanged;
            // The page tells each step on the board (hp-replay-step); only the app's own server is heard.
            web.WebMessageReceived += (_, e) =>
            {
                if (ReferenceEquals(web, _web) && IsOurs(web.Source, model.Url))
                {
                    model.ReadPageMessage(e.Body);
                }
            };
            _web = web;
            WebHost.Content = web;
            web.Source = model.Url;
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
            windows.UserDataFolder = Path.Combine(AppPaths.Cache, "webview2");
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
