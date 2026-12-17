using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;

namespace Hearthpulse.UI.Main.Match;

/// <summary>
/// The 3D replay's window (<c>docs/replay-3d.md</c>), as WPF's: the player's page in the system web view
/// (<see cref="NativeWebView"/>: WebView2 on Windows with its profile in the app's cache, WebKit on macOS and Linux). No
/// web view: the notice says so and offers the browser. One window per game: pressing "3D replay" again brings it up.
/// </summary>
public partial class ReplayPlayerWindow : Window
{
    private static readonly Dictionary<string, ReplayPlayerWindow> OpenWindows = new(StringComparer.Ordinal);

    private readonly Replay3DViewModel _model = null!;
    private NativeWebView? _web;

    /// <summary>For the XAML loader only.</summary>
    public ReplayPlayerWindow() => InitializeComponent();

    public ReplayPlayerWindow(Replay3DViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        InitializeComponent();
        _model = model;
        DataContext = model;
        model.PropertyChanged += OnModelChanged;
        Opened += (_, _) => ShowPage();
        Closed += (_, _) =>
        {
            model.PropertyChanged -= OnModelChanged;
            OpenWindows.Remove(model.Key);
            WebHost.Content = null;
            _web = null;
        };
    }

    /// <summary>Opens the game's window, or brings up the one already open for it.</summary>
    public static ReplayPlayerWindow Open(Replay3DViewModel model, Window? owner)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (OpenWindows.TryGetValue(model.Key, out var open))
        {
            if (open.WindowState == WindowState.Minimized)
            {
                open.WindowState = WindowState.Normal;
            }

            open.Activate();
            return open;
        }

        // Not owned: the replay is a window of its own (the taskbar, another screen), not kept above the main one.
        var window = new ReplayPlayerWindow(model);
        if (owner is { IsVisible: true })
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            var scale = owner.RenderScaling;
            window.Position = new PixelPoint(
                owner.Position.X + (int)Math.Max(0, (owner.Bounds.Width - window.Width) / 2 * scale),
                owner.Position.Y + (int)Math.Max(0, (owner.Bounds.Height - window.Height) / 2 * scale));
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        OpenWindows[model.Key] = window;
        window.Show();
        return window;
    }

    /// <summary>The web view on screen (null before the page or without one), for the render check.</summary>
    internal NativeWebView? Web => _web;

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Replay3DViewModel.ShowPlayer))
        {
            // "Check again" found the pack: the page loads now.
            ShowPage();
        }
    }

    private void ShowPage()
    {
        if (_web is not null || !_model.ShowPlayer || !IsVisible)
        {
            return;
        }

        try
        {
            var web = new NativeWebView { Background = new SolidColorBrush(Color.FromRgb(0x0B, 0x0D, 0x12)) };
            web.EnvironmentRequested += OnEnvironmentRequested;
            web.NewWindowRequested += OnNewWindowRequested;
            web.PropertyChanged += OnWebChanged;
            _web = web;
            WebHost.Content = web;
            web.Source = _model.Url;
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
        if (e.Property == NativeWebView.AdapterInfoProperty && sender is NativeWebView web)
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

    private void NoWebView()
    {
        if (_web is { } web)
        {
            web.PropertyChanged -= OnWebChanged;
        }

        WebHost.Content = null;
        _web = null;
        _model.WebViewMissing = true;
    }
}
