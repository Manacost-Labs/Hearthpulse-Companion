using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Replay3D;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Hearthpulse.App.Main.Match;

/// <summary>
/// The 3D replay's page (<c>docs/replay-3d.md</c>) for its <see cref="Replay3DViewModel"/> (the DataContext): the
/// player in WebView2, its profile in the app's cache (<c>cache/webview2</c>), or the notice when the pack or the
/// runtime is missing. A <see cref="WebView2"/> (a window of its own: the fastest way the page is drawn) in its window
/// and in the match page (<see cref="Inline"/>); there it is clipped to the page's scroll viewer by hand (a window is
/// drawn over WPF, so the page would scroll it over the header). The composition control would need the Windows SDK
/// projection (a ~25 MB assembly) and copies each frame. A new model replaces the page; none lets it go, with its GPU work.
/// The page is the player's <c>embed=app</c> in the theme's colours ("In the app's colours"): the theme goes with the
/// address and again on load and on every theme change, a step to show as <c>hp-replay-goto</c>, both through
/// <see cref="CoreWebView2.PostWebMessageAsJson"/>; a player without them is opened again at the step.
/// </summary>
public partial class ReplayPlayerView : UserControl
{
    private Replay3DViewModel? _model;
    private FrameworkElement? _web;
    private int _generation;
    private ScrollViewer? _scroller;
    private Int32Rect? _clip;
    private bool _navigated;
    private int _pendingGoTo = -1;
    private int _goTo;
    private bool _measuring;
    private double _measuredAt = -1;

    public ReplayPlayerView()
    {
        InitializeComponent();
        SetUpCardTip();
        DataContextChanged += (_, e) => Attach(e.NewValue as Replay3DViewModel);
        Loaded += (_, _) =>
        {
            Watch(Inline ? FindScroller() : null);
            ThemeEngine.Applied -= OnThemeApplied;
            ThemeEngine.Applied += OnThemeApplied;
            ShowPage();
        };
        Unloaded += (_, _) =>
        {
            Watch(null);
            ThemeEngine.Applied -= OnThemeApplied;
        };
    }

    /// <summary>
    /// In the match page: drawn in its visuals at the page's width and as tall as the board at 16:9 across it with the
    /// page's own bar under it (no strips at its sides or above it); the window and the browser are on the switch row.
    /// </summary>
    public bool Inline
    {
        get;
        set
        {
            field = value;
            if (value)
            {
                TopBar.Visibility = Visibility.Collapsed;
            }

            InvalidateMeasure();
        }
    }

    /// <summary>The web view on screen (null before the page or without a runtime), for the render check.</summary>
    internal IWebView2? Web => _web as IWebView2;

    /// <summary>"Open in a window" was pressed in the match page: the page there takes the game from this step.</summary>
    public event EventHandler<int>? WindowRequested;

    /// <summary>Lets the page go (the window closed): the step it was on goes back to its model.</summary>
    public void Release() => Attach(null);

    /// <summary>"Open in a window" on the match page's switch row: the window takes the game from the board's step.</summary>
    public void RequestWindow() => OpenWindowAsync().Forget("3D replay window from the match page");

    /// <summary>Keyboard focus into the page, so the arrows step the board (the view shows on the Replay tab).</summary>
    public void FocusPage()
    {
        if (_web is { IsVisible: true } web)
        {
            web.Focus();
        }
    }

    /// <summary>The active theme's colours and corners for the page, from its resources (null outside the app).</summary>
    internal static ReplayPlayerTheme? ThemeOf(FrameworkElement at)
    {
        string? Css(string key) => at.TryFindResource(key) switch
        {
            Color c => ReplayPlayerTheme.Css(c.A, c.R, c.G, c.B),
            SolidColorBrush b => ReplayPlayerTheme.Css(b.Color.A, b.Color.R, b.Color.G, b.Color.B),
            _ => null,
        };

        if (Css("BgColor") is not { } bg || Css("SurfaceColor") is not { } surface || Css("BorderColor") is not { } border
            || Css("TextColor") is not { } text || Css("MutedColor") is not { } muted || Css("AccentColor") is not { } accent
            || Css("OnAccent") is not { } onAccent)
        {
            return null;
        }

        var radius = at.TryFindResource("RadiusMedium") is CornerRadius corner ? corner.TopLeft : 0;
        return new ReplayPlayerTheme(bg, surface, border, text, muted, accent, onAccent, ReplayPlayerTheme.RadiusOf(radius));
    }

    /// <summary>The page area's colour until the page draws: the theme's background.</summary>
    private System.Drawing.Color PageBackground() => TryFindResource("BgColor") is Color c
        ? System.Drawing.Color.FromArgb(255, c.R, c.G, c.B)
        : System.Drawing.Color.Black;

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

        LetGoAsync(model, web).Forget("3D replay page");
    }

    private static async Task LetGoAsync(Replay3DViewModel model, FrameworkElement web)
    {
        try
        {
            if (web is IWebView2 { CoreWebView2: not null } view)
            {
                model.ReportStep(await StepOfAsync(view).ConfigureAwait(true));
            }
        }
        finally
        {
            (web as IDisposable)?.Dispose();
        }
    }

    /// <summary>The player's step (<c>.hp-player</c>'s <c>data-step</c>); -1 when the page has none yet.</summary>
    internal static async Task<int> StepOfAsync(IWebView2 view)
    {
        try
        {
            var json = await view.ExecuteScriptAsync("document.querySelector('.hp-player')?.dataset.step ?? ''").ConfigureAwait(true);
            var text = json.Trim('"');
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var step) ? step : -1;
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or ObjectDisposedException)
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
        else if (e.PropertyName == nameof(Replay3DViewModel.Step) && Inline)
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

    /// <summary>The theme changed (the open window; the match page is built again with its page): the page takes it.</summary>
    private void OnThemeApplied(object? sender, EventArgs e)
    {
        if (_web is WebView2 web)
        {
            web.DefaultBackgroundColor = PageBackground();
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

    /// <summary>A message to the page (the player's <c>hp-replay-*</c>); a page that does not know it ignores it.</summary>
    private void Post(string json)
    {
        if (_web is IWebView2 { CoreWebView2: { } core })
        {
            try
            {
                core.PostWebMessageAsJson(json);
            }
            catch (Exception ex) when (ex is InvalidOperationException or COMException or ObjectDisposedException)
            {
                Diag.Info($"3D replay: message not sent ({ex.Message})");
            }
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

        if (generation == _generation && ask == _goTo && _model is { } shown && _web is IWebView2 { CoreWebView2: not null } web)
        {
            Diag.Info($"3D replay: the page did not go to step {step}; opened again there");
            _navigated = false;
            _measuredAt = -1;
            web.Source = ReplayEmbed.Embedded(ReplayEmbed.WithStep(shown.Url, step), ThemeOf(this));
        }
    }

    private async Task OpenWindowAsync()
    {
        var step = _web is IWebView2 { CoreWebView2: not null } view ? await StepOfAsync(view).ConfigureAwait(true) : -1;
        WindowRequested?.Invoke(this, step);
    }

    private void ShowPage()
    {
        if (_web is not null || _model is not { ShowPlayer: true } model || !IsLoaded)
        {
            return;
        }

        ShowPageAsync(model, ++_generation).Forget("3D replay web view");
    }

    private async Task ShowPageAsync(Replay3DViewModel model, int generation)
    {
        var element = new PlayerWebView { DefaultBackgroundColor = PageBackground() };
        var web = (IWebView2)element;
        _web = element;
        _clip = null;
        _navigated = false;
        _measuredAt = -1;
        element.SizeChanged += (_, e) =>
        {
            ClipToPage();
            if (e.WidthChanged && _measuredAt >= 0 && Math.Abs(e.NewSize.Width - _measuredAt) >= 1)
            {
                MeasureChrome();
            }
        };
        element.LayoutUpdated += (_, _) => ClipToPage();
        bool Gone() => generation != _generation;
        try
        {
            var environment = await CoreWebView2Environment.CreateAsync(null, PlayerWebProfile.Folder,
                new CoreWebView2EnvironmentOptions(PlayerWebProfile.BrowserArguments)).ConfigureAwait(true);
            if (Gone())
            {
                (element as IDisposable)?.Dispose();
                return;
            }

            WebHost.Content = element;
            await web.EnsureCoreWebView2Async(environment).ConfigureAwait(true);
            if (Gone())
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
            // The page tells each step on the board (hp-replay-step); only the app's own server is heard.
            web.CoreWebView2.WebMessageReceived += (_, e) =>
            {
                if (!Gone() && IsOurs(e.Source, model.Url))
                {
                    model.ReadPageMessage(e.WebMessageAsJson);
                }
            };
            web.CoreWebView2.NavigationCompleted += (_, e) =>
            {
                if (Gone() || !e.IsSuccess)
                {
                    return;
                }

                // The player's script has run: the theme again (it came with the address too), a step asked meanwhile.
                _navigated = true;
                SendTheme();
                if (_pendingGoTo >= 0)
                {
                    var step = _pendingGoTo;
                    _pendingGoTo = -1;
                    GoToAsync(step).Forget("3D replay step");
                }

                MeasureChrome();
            };
            web.Source = ReplayEmbed.Embedded(model.PageUrl, ThemeOf(this));
            ClipToPage();
        }
        catch (Exception ex) when (Gone() && ex is ObjectDisposedException or OperationCanceledException or InvalidOperationException)
        {
            // Let go while the web view was starting: nothing to show it in.
        }
        catch (WebView2RuntimeNotFoundException ex)
        {
            Diag.Info($"3D replay: no WebView2 runtime ({ex.Message})");
            NoWebView(model, element, generation);
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException or IOException or UnauthorizedAccessException)
        {
            Diag.Error("3D replay: the web view did not start", ex);
            NoWebView(model, element, generation);
        }
    }

    /// <summary>A message from the player's page itself: same scheme, host and port as its address.</summary>
    internal static bool IsOurs(string? source, Uri page) =>
        Uri.TryCreate(source, UriKind.Absolute, out var from)
        && Uri.Compare(from, page, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;

    private void NoWebView(Replay3DViewModel model, FrameworkElement web, int generation)
    {
        (web as IDisposable)?.Dispose();
        if (generation != _generation)
        {
            return;
        }

        WebHost.Content = null;
        _web = null;
        model.WebViewMissing = true;
    }

    /// <summary>The page's scroll viewer (the match page's), whose viewport the inline page is clipped to.</summary>
    private ScrollViewer? FindScroller()
    {
        for (DependencyObject? at = VisualTreeHelper.GetParent(this); at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (at is ScrollViewer scroller)
            {
                return scroller;
            }
        }

        return null;
    }

    private void Watch(ScrollViewer? scroller)
    {
        if (_scroller is not null)
        {
            _scroller.ScrollChanged -= OnScrolled;
        }

        _scroller = scroller;
        if (scroller is not null)
        {
            scroller.ScrollChanged += OnScrolled;
        }

        _clip = null;
        ClipToPage();
    }

    private void OnScrolled(object sender, ScrollChangedEventArgs e) => ClipToPage();

    /// <summary>
    /// The web view's window drawn only where the page's viewport shows it (device pixels of the window): none when the
    /// page has scrolled it out, all of it (no region) when it is all in view. Set only when it changes.
    /// </summary>
    private void ClipToPage()
    {
        if (_web is not WebView2 { Handle: var hwnd } web || hwnd == IntPtr.Zero || _scroller is not { } scroller || !web.IsVisible
            || !scroller.IsAncestorOf(web) || web.ActualWidth <= 0 || web.ActualHeight <= 0)
        {
            return;
        }

        var box = web.TransformToAncestor(scroller).TransformBounds(new Rect(web.RenderSize));
        var view = Rect.Intersect(box, new Rect(0, 0, scroller.ViewportWidth, scroller.ViewportHeight));
        var dpi = VisualTreeHelper.GetDpi(web);
        Int32Rect clip;
        if (view.IsEmpty)
        {
            clip = new Int32Rect(0, 0, 0, 0);
        }
        else
        {
            var left = (int)Math.Floor((view.Left - box.Left) * dpi.DpiScaleX);
            var top = (int)Math.Floor((view.Top - box.Top) * dpi.DpiScaleY);
            clip = new Int32Rect(left, top, (int)Math.Ceiling((view.Right - box.Left) * dpi.DpiScaleX) - left, (int)Math.Ceiling((view.Bottom - box.Top) * dpi.DpiScaleY) - top);
        }

        var whole = view.Width >= box.Width - 0.5 && view.Height >= box.Height - 0.5;
        if (whole ? _clip is null : _clip == clip)
        {
            return;
        }

        _clip = whole ? null : clip;
        var region = whole ? IntPtr.Zero : Native.CreateRectRgn(clip.X, clip.Y, clip.X + clip.Width, clip.Y + clip.Height);
        if (Native.SetWindowRgn(hwnd, region, true) == 0 && region != IntPtr.Zero)
        {
            Native.DeleteObject(region);
        }
    }
}
