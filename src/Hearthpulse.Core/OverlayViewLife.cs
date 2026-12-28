namespace Hearthpulse.Core;

/// <summary>
/// Shared WPF and Avalonia overlay timing. A brief absence of the game's window keeps the existing panels.
/// </summary>
public sealed class OverlayViewLife
{
    private DateTime? _goneAt;
    private (int Width, int Height) _size;
    private string? _shown;

    /// <summary>Follow the pointer and the game window closely only while the overlay is visible.</summary>
    public static TimeSpan ActiveTick { get; } = TimeSpan.FromMilliseconds(33);

    /// <summary>Check for focus ten times a second when hidden and for a missing game twice a second.</summary>
    public static TimeSpan TickInterval(bool gameWindow, bool visible) =>
        !gameWindow ? TimeSpan.FromMilliseconds(500) : visible ? ActiveTick : TimeSpan.FromMilliseconds(100);

    /// <summary>A stable window should not allocate a new log message every frame.</summary>
    public string ShownOverGame(int width, int height)
    {
        if (_size != (width, height) || _shown is null)
        {
            _size = (width, height);
            _shown = $"shown over Hearthstone {width}x{height}";
        }

        return _shown;
    }

    /// <summary>Called on every overlay tick; true once per absence of the game's window, when the wait is over.</summary>
    public bool ReleaseDue(bool gameWindow, DateTime now)
    {
        if (gameWindow)
        {
            _goneAt = null;
            return false;
        }

        _goneAt ??= now;
        if (now - _goneAt < MemoryTrimmer.HiddenWindowRelease)
        {
            return false;
        }

        _goneAt = DateTime.MaxValue;
        return true;
    }
}
