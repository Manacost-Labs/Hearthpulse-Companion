using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Hearthpulse.Desktop.Platform;

/// <summary>Reads a CoreFoundation string. A file of its own: the tests compile it too and read real strings on macOS.</summary>
[SupportedOSPlatform("macos")]
internal static class MacText
{
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    public static string? Read(IntPtr cfString)
    {
        if (cfString == IntPtr.Zero)
        {
            return null;
        }

        var length = CFStringGetLength(cfString);
        var buffer = new char[length];
        CFStringGetCharacters(cfString, new CFRange { Location = 0, Length = length }, buffer);
        return new string(buffer);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CFRange
    {
        public nint Location, Length;
    }

    [DllImport(CoreFoundation)] private static extern nint CFStringGetLength(IntPtr s);

    // Unicode is required: by default a char[] is marshalled as ANSI, one byte a character, and "Hearthstone" came back
    // as "H\0e\0a\0r\0t\0h" - the game's window was never recognised.
    [DllImport(CoreFoundation, CharSet = CharSet.Unicode)]
    private static extern void CFStringGetCharacters(IntPtr s, CFRange range, [Out] char[] buffer);
}
