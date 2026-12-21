using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Hearthpulse.App.Main.Report;

/// <summary>Keeps a dialog that sizes to its content inside the work area of its screen ("Report a problem", Feedback).</summary>
internal static class ScreenFit
{
    /// <summary>Before <paramref name="window"/> is shown: no taller than <paramref name="owner"/>'s screen allows.</summary>
    public static void Cap(Window window, Window? owner)
    {
        if (owner is not null && WorkArea(owner) is { } area)
        {
            window.MaxHeight = area.Height;
        }
    }

    /// <summary>A window that grew taller moves up rather than past the screen's bottom edge.</summary>
    public static void Keep(Window window)
    {
        if (!window.IsVisible || WorkArea(window) is not { } area)
        {
            return;
        }

        window.MaxHeight = area.Height;
        if (window.Top + window.ActualHeight > area.Bottom)
        {
            window.Top = Math.Max(area.Top, area.Bottom - window.ActualHeight);
        }
    }

    /// <summary>The work area of the screen <paramref name="window"/> is on, in its device-independent units.</summary>
    private static Rect? WorkArea(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        var area = Forms.Screen.FromHandle(handle).WorkingArea;
        var dpi = VisualTreeHelper.GetDpi(window);
        return new Rect(area.Left / dpi.DpiScaleX, area.Top / dpi.DpiScaleY, area.Width / dpi.DpiScaleX, area.Height / dpi.DpiScaleY);
    }
}
