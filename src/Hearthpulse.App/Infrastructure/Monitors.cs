using System.Runtime.InteropServices;

namespace Hearthpulse.App.Infrastructure;

/// <summary>A monitor in screen pixels: all of it, and the part the taskbar leaves free.</summary>
internal readonly record struct MonitorArea(Native.RECT Bounds, Native.RECT WorkArea, bool Primary);

/// <summary>Windows' monitors (WPF itself only knows the primary one, in its own units).</summary>
internal static partial class Monitors
{
    private const uint MonitorDefaultToNearest = 2;

    public static unsafe IReadOnlyList<MonitorArea> All()
    {
        var found = new List<MonitorArea>();
        var handle = GCHandle.Alloc(found);
        try
        {
            EnumDisplayMonitors(0, 0, &OnMonitor, GCHandle.ToIntPtr(handle));
        }
        finally
        {
            handle.Free();
        }

        return found;
    }

    /// <summary>The monitor <paramref name="window"/> is on, or the nearest one.</summary>
    public static MonitorArea? Of(nint window) => Read(MonitorFromWindow(window, MonitorDefaultToNearest));

    [UnmanagedCallersOnly]
    private static int OnMonitor(nint monitor, nint context, nint area, nint state)
    {
        if (GCHandle.FromIntPtr(state).Target is List<MonitorArea> found && Read(monitor) is { } read)
        {
            found.Add(read);
        }

        return 1;
    }

    private static MonitorArea? Read(nint monitor)
    {
        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        return GetMonitorInfo(monitor, ref info) ? new MonitorArea(info.rcMonitor, info.rcWork, (info.dwFlags & 1) != 0) : null;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public Native.RECT rcMonitor;
        public Native.RECT rcWork;
        public uint dwFlags;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool EnumDisplayMonitors(nint context, nint clip, delegate* unmanaged<nint, nint, nint, nint, int> callback, nint state);

    [LibraryImport("user32.dll")]
    private static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
}
