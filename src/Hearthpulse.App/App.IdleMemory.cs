using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;

namespace Hearthpulse.App;

/// <summary>The overlay follows the game's window. With both windows gone the host can release art and graphics resources.</summary>
public partial class App
{
    /// <summary>The overlay hidden with Ctrl+Shift+H, kept while there is no overlay window.</summary>
    private bool _overlaySuppressed;

    private void CheckGameWindow()
    {
        if (_waitForGame.IsEnabled && Native.FindHearthstoneWindow() != IntPtr.Zero)
        {
            ShowOverlay();
        }
    }

    private void ShowOverlay()
    {
        if (_overlay is null)
        {
            _waitForGame.Stop();
            _overlay = CreateOverlay();
            _overlay.Show();
        }
    }

    private OverlayWindow CreateOverlay()
    {
        EnsureTheme();
        var overlay = new OverlayWindow(_overlayViewModel, _settings);
        overlay.LayoutChanged += OnSettingsChanged;
        overlay.PanelLockChanged += () => _main?.SyncOverlaySwitch();
        overlay.HoveredHero = _session.HoveredLeaderboardHero;
        overlay.Suppressed = _overlaySuppressed;
        overlay.GameGone += () => ReleaseOverlay(overlay);
        return overlay;
    }

    /// <summary>
    /// The game's window has been gone for a minute: the overlay window goes with every panel it built, and is built
    /// again when the game window is next seen, as after a start.
    /// </summary>
    private void ReleaseOverlay(OverlayWindow overlay)
    {
        if (!ReferenceEquals(overlay, _overlay) || _renderDir is not null)
        {
            return;
        }

        _overlaySuppressed = overlay.Suppressed;
        _overlay = null!;
        overlay.Close();
        _waitForGame.Start();
        Diag.Info("Overlay window let go: the game is closed");
        _session.RequestMemoryTrimWhenWindowAway(windowLetGo: true);
        ReleaseGraphicsAsync().Forget("Graphics release");
    }

    /// <summary>
    /// With the last window gone, decoded art is dropped (its files stay on disk) and the graphics device is given back.
    /// WPF keeps the device and the driver's upload buffers after its last window has closed, about 60 MB private; its
    /// render thread lets them go when the process is switched to software rendering, but only once it has something to
    /// draw - a hidden 1×1 window here. The next window gets a new device.
    /// </summary>
    private async Task ReleaseGraphicsAsync()
    {
        if (_main is not null || _overlay is not null || Windows.Count > 0)
        {
            return;
        }

        CardArt.DropDecoded();
        CardRender.DropDecoded();
        if (RenderOptions.ProcessRenderMode == RenderMode.SoftwareOnly)
        {
            // The player's own setting: there is no device.
            return;
        }

        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        try
        {
            using var probe = new HwndSource(new HwndSourceParameters("Hearthpulse graphics release", 1, 1) { WindowStyle = 0 })
            {
                RootVisual = new System.Windows.Shapes.Rectangle(),
            };
            await Task.Delay(500);
        }
        finally
        {
            RenderOptions.ProcessRenderMode = RenderMode.Default;
        }
    }
}
