namespace Hearthpulse.Core;

/// <summary>
/// When the Avalonia overlay lets go of its panels: once the game's window has been gone for
/// <see cref="MemoryTrimmer.HiddenWindowRelease"/>. A game restarted sooner, or minimized for a moment, finds them as they
/// were.
/// </summary>
public sealed class OverlayViewLife
{
    private DateTime? _goneAt;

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
