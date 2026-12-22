using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // the app's window in front: the menu must not take its own activation for a click elsewhere
    public void A_right_click_on_the_tray_icon_opens_its_menu_and_a_double_click_the_app(bool appInFront)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                ClickTheIcon(appInFront);
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw new InvalidOperationException("The tray icon failed", failure);
        }
    }

    private static void ClickTheIcon(bool appInFront)
    {
        const int Callback = 0x0400 + 1024;
        var window = new System.Windows.Window { Width = 300, Height = 200, Content = new TextBox() };
        if (appInFront)
        {
            window.Show();
            window.Activate();
            ((TextBox)window.Content).Focus();
            Pump(TimeSpan.FromMilliseconds(300));
        }

        var seen = new List<string>();
        ContextMenu? menu = null;
        using var tray = new TrayIcon("Hearthpulse test", () => seen.Add("open"), () =>
        {
            menu = new ContextMenu();
            menu.Items.Add(new MenuItem { Header = "One" });
            menu.Opened += (_, _) => seen.Add("menu opened");
            menu.Closed += (_, _) => seen.Add("menu closed");
            return menu;
        });

        PostMessage(tray.Handle, Callback, 1, 0x0203); // WM_LBUTTONDBLCLK
        PostMessage(tray.Handle, Callback, 1, 0x0205); // WM_RBUTTONUP
        Pump(TimeSpan.FromMilliseconds(700));

        Assert.Equal(["open", "menu opened"], seen);
        Assert.True(menu!.IsOpen);
        var popup = Assert.IsType<HwndSource>(System.Windows.PresentationSource.FromVisual(menu));
        Assert.True(IsWindowVisible(popup.Handle));
        menu.IsOpen = false;
        // WPF says "closed" once the menu has faded out (150 ms), which it does only where Windows animates menus: this
        // PC does, a CI machine does not.
        for (var waited = 0; waited < 20 && !string.Equals(seen[^1], "menu closed", StringComparison.Ordinal); waited++)
        {
            Pump(TimeSpan.FromMilliseconds(100));
        }

        Assert.Equal("menu closed", seen[^1]);
        window.Close();
    }

    private static void Pump(TimeSpan time)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = time };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(nint window, int message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(nint window);
}
