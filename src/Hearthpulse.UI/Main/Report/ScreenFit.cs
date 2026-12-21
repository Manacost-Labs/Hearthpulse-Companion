using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace Hearthpulse.UI.Main.Report;

/// <summary>Keeps a dialog that sizes to its content inside the work area of its screen ("Report a problem", Feedback).</summary>
internal static class ScreenFit
{
    /// <summary>The screen under the window's top-left corner, else the primary one; null where there are none (headless).</summary>
    public static Screen? ScreenOf(Window window)
    {
        var all = window.Screens.All;
        var corner = new PixelPoint(window.Position.X + 1, window.Position.Y + 1);
        return all.FirstOrDefault(s => s.Bounds.Contains(corner)) ?? all.FirstOrDefault(s => s.IsPrimary) ?? all.FirstOrDefault();
    }

    /// <summary>Before <paramref name="window"/> is shown: no taller than <paramref name="owner"/>'s screen allows.</summary>
    public static void Cap(Window window, TopLevel? owner)
    {
        if (owner is Window main && ScreenOf(main) is { } screen)
        {
            window.MaxHeight = screen.WorkingArea.Height / screen.Scaling;
        }
    }

    /// <summary>A window that grew taller moves up rather than past the screen's bottom edge.</summary>
    public static void Keep(Window window)
    {
        if (!window.IsVisible || ScreenOf(window) is not { } screen)
        {
            return;
        }

        var area = screen.WorkingArea;
        window.MaxHeight = area.Height / screen.Scaling;
        var height = (int)Math.Ceiling((window.FrameSize?.Height ?? window.Bounds.Height) * window.DesktopScaling);
        if (window.Position.Y + height > area.Bottom)
        {
            window.Position = new PixelPoint(window.Position.X, Math.Max(area.Y, area.Bottom - height));
        }
    }
}
