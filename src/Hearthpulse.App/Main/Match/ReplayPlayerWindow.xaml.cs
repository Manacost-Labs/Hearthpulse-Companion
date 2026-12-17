using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Hearthpulse.App.Main.Match;

/// <summary>
/// The 3D replay's window (<c>docs/replay-3d.md</c>): the player's page in WebView2, its profile in the app's cache
/// (<c>cache/webview2</c>), so nothing lands next to the exe. No WebView2 runtime: the notice says so and offers the
/// browser. One window per game: pressing "3D replay" again brings it up.
/// </summary>
public partial class ReplayPlayerWindow : Window
{
    // The player's background (its CSS): the page area stays this colour until the first frame is drawn.
    private static readonly System.Drawing.Color PageBackground = System.Drawing.Color.FromArgb(0x0B, 0x0D, 0x12);
    private static readonly Dictionary<string, ReplayPlayerWindow> OpenWindows = new(StringComparer.Ordinal);

    private readonly Replay3DViewModel _model;
    private WebView2? _web;
    private bool _closed;

    public ReplayPlayerWindow(Replay3DViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        InitializeComponent();
        _model = model;
        DataContext = model;
        model.PropertyChanged += OnModelChanged;
        Loaded += (_, _) => ShowPage();
        Closed += (_, _) =>
        {
            _closed = true;
            model.PropertyChanged -= OnModelChanged;
            OpenWindows.Remove(model.Key);
            _web?.Dispose();
            _web = null;
        };
    }

    /// <summary>Opens the game's window over <paramref name="owner"/>, or brings up the one already open for it.</summary>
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
            window.Left = owner.Left + Math.Max(0, (owner.ActualWidth - window.Width) / 2);
            window.Top = owner.Top + Math.Max(0, (owner.ActualHeight - window.Height) / 2);
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        OpenWindows[model.Key] = window;
        window.Show();
        return window;
    }

    /// <summary>The web view on screen (null before the page or without a runtime), for the render check.</summary>
    internal WebView2? Web => _web;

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
        if (_web is not null || !_model.ShowPlayer || !IsLoaded)
        {
            return;
        }

        ShowPageAsync().Forget("3D replay web view");
    }

    private async Task ShowPageAsync()
    {
        var web = new WebView2 { DefaultBackgroundColor = PageBackground };
        _web = web;
        try
        {
            var folder = Path.Combine(AppPaths.Cache, "webview2");
            var environment = await CoreWebView2Environment.CreateAsync(null, folder).ConfigureAwait(true);
            if (_closed)
            {
                return;
            }

            WebHost.Content = web;
            await web.EnsureCoreWebView2Async(environment).ConfigureAwait(true);
            if (_closed)
            {
                return;
            }

            var settings = web.CoreWebView2.Settings;
            settings.AreDevToolsEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.AreDefaultContextMenusEnabled = false;
            // A link in the page opens in the browser, not in a second web view window.
            web.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var link) && (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp))
                {
                    SystemBrowser.Open(link);
                }
            };
            web.Source = _model.Url;
        }
        catch (Exception ex) when (_closed && ex is ObjectDisposedException or OperationCanceledException or InvalidOperationException)
        {
            // The window closed while the web view was starting: nothing to show it in.
        }
        catch (WebView2RuntimeNotFoundException ex)
        {
            Diag.Info($"3D replay: no WebView2 runtime ({ex.Message})");
            NoWebView(web);
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or IOException or UnauthorizedAccessException)
        {
            Diag.Error("3D replay: the web view did not start", ex);
            NoWebView(web);
        }
    }

    private void NoWebView(WebView2 web)
    {
        WebHost.Content = null;
        web.Dispose();
        _web = null;
        if (!_closed)
        {
            _model.WebViewMissing = true;
        }
    }
}
