using System.Windows;
using System.Windows.Media;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;

namespace Hearthpulse.App.Overlay;

/// <summary>What the overlay window holds of the screen: its surface once the game has gone, its panels' backgrounds.</summary>
public partial class OverlayWindow
{
    internal void NoteGameGone(DateTime now)
    {
        if (_hearthstone != IntPtr.Zero)
        {
            _gameGoneAt = null;
        }
        else if (now - (_gameGoneAt ??= now) >= MemoryTrimmer.HiddenWindowRelease)
        {
            _gameGoneAt = null;
            GameGone?.Invoke();
        }
    }

    /// <summary>
    /// Once the game has closed, the window goes back to the 1×1 it starts with: sized to the game it keeps a transparent
    /// surface of the game's size and the render memory behind it (about 68 MB working set and 30-35 MB private for 4K,
    /// docs/perf-architecture-audit.md, stages 11 and 17). A minimized game keeps it: the player comes back to it soon.
    /// The next game window found is followed again from scratch (<see cref="_lastRect"/> reset).
    /// </summary>
    private void ReleaseSurface()
    {
        if (_hearthstone != IntPtr.Zero || _lastRect.Equals(default(Native.RECT)))
        {
            return;
        }

        _lastRect = default;
        Native.SetWindowPos(_hwnd, IntPtr.Zero, 0, 0, 1, 1, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    /// <summary>
    /// The opacity setting fades only the panels' backgrounds (R06): faded copies of the theme's backdrop brushes go into
    /// this window's resources, and the overlay's markup takes them as dynamic resources. Text stays opaque.
    /// </summary>
    internal void FadeBackdrops(double opacity)
    {
        if (opacity.Equals(_backdropOpacity))
        {
            return;
        }

        _backdropOpacity = opacity;
        foreach (var key in OverlayViewModel.BackdropBrushes)
        {
            // Fully opaque, the theme's own brush. A theme change recreates this window, so copies never go stale.
            if (opacity >= 1)
            {
                Resources.Remove(key);
            }
            else if (Application.Current?.TryFindResource(key) is Brush brush)
            {
                var faded = brush.Clone();
                faded.Opacity = brush.Opacity * opacity;
                faded.Freeze();
                Resources[key] = faded;
            }
        }
    }
}
