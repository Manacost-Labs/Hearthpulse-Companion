using System.Runtime.InteropServices;
using Hearthpulse.Desktop.Platform;

namespace Hearthpulse.Tests;

/// <summary>
/// The overlay finds Hearthstone on macOS by the window owner's name, a CoreFoundation string. The check needs the real
/// CoreFoundation, so it does its work on the macOS runner only.
/// </summary>
public class MacTextTests
{
    [Theory]
    [InlineData("Hearthstone")]
    [InlineData("Пункт управления")]
    [InlineData("")]
    public void A_window_owner_name_is_read_as_it_is(string name)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        var text = CFStringCreateWithCharacters(IntPtr.Zero, name, name.Length);
        try
        {
            Assert.Equal(name, MacText.Read(text));
        }
        finally
        {
            CFRelease(text);
        }
    }

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation", CharSet = CharSet.Unicode)]
    private static extern IntPtr CFStringCreateWithCharacters(IntPtr allocator, string characters, nint count);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(IntPtr value);
}
