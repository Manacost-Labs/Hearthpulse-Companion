using System.Runtime.InteropServices;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;

namespace Hearthpulse.App.Infrastructure;

/// <summary>
/// The app's icon in the notification area, straight on <c>Shell_NotifyIcon</c>. Windows Forms' <c>NotifyIcon</c> did the
/// same and brought that whole framework into the installer (25 MB unpacked). The menu is a WPF one, built at each
/// opening: always in the current theme, language and state.
/// </summary>
internal sealed partial class TrayIcon : IDisposable
{
    private const int CallbackMessage = 0x0400 + 1024;
    private const int WM_LBUTTONDBLCLK = 0x0203;
    private const int WM_RBUTTONUP = 0x0205;
    private const uint NIM_ADD = 0;
    private const uint NIM_MODIFY = 1;
    private const uint NIM_DELETE = 2;
    private const uint NIF_MESSAGE = 0x1;
    private const uint NIF_ICON = 0x2;
    private const uint NIF_TIP = 0x4;
    private const uint NIF_INFO = 0x10;
    private const uint NIIF_INFO = 0x1;
    private const int TipLength = 128;
    private const int InfoLength = 256;
    private const int InfoTitleLength = 64;

    private readonly HwndSource _window;
    private readonly int _taskbarCreated;
    private readonly nint _icon;
    private readonly Action _open;
    private readonly Func<ContextMenu> _menu;
    private string _tip;

    /// <param name="tip">The tooltip.</param>
    /// <param name="open">A double click.</param>
    /// <param name="menu">Builds the menu of a right click.</param>
    public TrayIcon(string tip, Action open, Func<ContextMenu> menu)
    {
        _tip = tip;
        _open = open;
        _menu = menu;
        _icon = LoadIcon();
        // Not a message-only window: those miss the broadcast that Explorer started again and the icon must be added anew.
        _window = new HwndSource(new HwndSourceParameters("Hearthpulse tray")
        {
            WindowStyle = unchecked((int)0x80000000), // WS_POPUP, never visible
            ExtendedWindowStyle = Native.WS_EX_TOOLWINDOW,
            Width = 0,
            Height = 0,
        });
        _window.AddHook(OnMessage);
        _taskbarCreated = (int)RegisterWindowMessage("TaskbarCreated");
        Add();
    }

    /// <summary>The hidden window the icon's clicks arrive at.</summary>
    internal nint Handle => _window.Handle;

    public void SetTip(string tip)
    {
        _tip = tip;
        var data = Data(NIF_TIP);
        ShellNotifyIcon(NIM_MODIFY, ref data);
    }

    /// <summary>A Windows notification from the icon.</summary>
    public void Notify(string title, string text)
    {
        var data = Data(NIF_INFO);
        data.dwInfoFlags = NIIF_INFO;
        unsafe
        {
            Copy(title, data.szInfoTitle, InfoTitleLength);
            Copy(text, data.szInfo, InfoLength);
        }

        ShellNotifyIcon(NIM_MODIFY, ref data);
    }

    public void Dispose()
    {
        var data = Data(0);
        ShellNotifyIcon(NIM_DELETE, ref data);
        _window.Dispose();
        if (_icon != 0)
        {
            DestroyIcon(_icon);
        }
    }

    private void Add()
    {
        var data = Data(NIF_MESSAGE | NIF_ICON | NIF_TIP);
        data.uCallbackMessage = CallbackMessage;
        data.hIcon = _icon;
        ShellNotifyIcon(NIM_ADD, ref data);
    }

    private NotifyIconData Data(uint flags)
    {
        var data = new NotifyIconData { cbSize = (uint)Marshal.SizeOf<NotifyIconData>(), hWnd = _window.Handle, uID = 1, uFlags = flags };
        unsafe
        {
            Copy(_tip, data.szTip, TipLength);
        }

        return data;
    }

    private nint OnMessage(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == _taskbarCreated)
        {
            Add();
        }
        else if (msg == CallbackMessage)
        {
            handled = true;
            switch ((int)lParam)
            {
                case WM_LBUTTONDBLCLK:
                    _open();
                    break;
                case WM_RBUTTONUP:
                    ShowMenu();
                    break;
            }
        }

        return 0;
    }

    private void ShowMenu()
    {
        var menu = _menu();
        menu.Placement = PlacementMode.MousePoint;
        // The icon's own window comes to the front first, so the arrow keys work in the menu and a click anywhere else
        // closes it. Not the menu's window after opening: taking the front from the main window closes the menu at once.
        SetForegroundWindow(_window.Handle);
        menu.IsOpen = true;
    }

    /// <summary>The exe's icon in the size of the notification area; Windows' plain app icon for an exe without one.</summary>
    private static nint LoadIcon()
    {
        const int IconGroup = 32512; // the id the C# compiler gives ApplicationIcon, and IDI_APPLICATION
        const uint IMAGE_ICON = 1;
        const uint LR_SHARED = 0x8000;
        var (width, height) = (GetSystemMetrics(49), GetSystemMetrics(50)); // SM_CXSMICON, SM_CYSMICON
        var own = LoadImage(GetModuleHandle(null), IconGroup, IMAGE_ICON, width, height, 0);
        return own != 0 ? own : LoadImage(0, IconGroup, IMAGE_ICON, width, height, LR_SHARED);
    }

    private static unsafe void Copy(string text, char* target, int length)
    {
        var count = Math.Min(text.Length, length - 1);
        text.AsSpan(0, count).CopyTo(new Span<char>(target, length));
        target[count] = '\0';
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal unsafe struct NotifyIconData
    {
        public uint cbSize;
        public nint hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public nint hIcon;
        public fixed char szTip[TipLength];
        public uint dwState;
        public uint dwStateMask;
        public fixed char szInfo[InfoLength];
        public uint uTimeoutOrVersion;
        public fixed char szInfoTitle[InfoTitleLength];
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }

    [LibraryImport("shell32.dll", EntryPoint = "Shell_NotifyIconW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ShellNotifyIcon(uint message, ref NotifyIconData data);

    [LibraryImport("user32.dll", EntryPoint = "RegisterWindowMessageW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint RegisterWindowMessage(string name);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint window);

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW")]
    private static partial nint LoadImage(nint module, nint name, uint type, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint icon);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandle(string? name);
}
