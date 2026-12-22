using System.Runtime.InteropServices;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.Presentation.Tests;

/// <summary>What replaced Windows Forms in the WPF app: the tray icon's native data and the list of monitors.</summary>
public sealed class WindowsShellTests
{
    [Fact]
    public void The_tray_icons_data_has_the_size_windows_expects() =>
        // NOTIFYICONDATAW on x64: Shell_NotifyIcon refuses any other cbSize.
        Assert.Equal(976, Marshal.SizeOf<TrayIcon.NotifyIconData>());

    [Fact]
    public void Every_monitor_is_listed_with_one_primary_at_the_origin()
    {
        var monitors = Monitors.All();

        var primary = Assert.Single(monitors, m => m.Primary);
        Assert.Equal((0, 0), (primary.Bounds.Left, primary.Bounds.Top));
        Assert.All(monitors, m =>
        {
            Assert.True(m.Bounds is { Width: > 0, Height: > 0 });
            Assert.True(m.WorkArea.Width <= m.Bounds.Width && m.WorkArea.Height <= m.Bounds.Height);
        });
        Assert.Equal(primary, Monitors.Of(0));
    }
}
