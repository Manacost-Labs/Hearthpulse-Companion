using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Hearthpulse.Core;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// The card art a control draws by itself: what CardArt holds in memory, else null, and then the art is asked for once per
/// card and the control draws again when it arrives and <paramref name="draws"/> says the card is still on it. UI thread
/// only. Same as the WPF TokenArt.
/// </summary>
internal sealed class TokenArt(Control owner, Func<string, bool> draws)
{
    /// <summary>The cards whose art the control waits for, so a redraw meanwhile does not ask again.</summary>
    private readonly HashSet<string> _awaiting = [];

    /// <summary>How long arrived art waits for the rest of the element's: a strip redraws whole, and Home's first show brings dozens.</summary>
    private static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(100);

    private bool _undrawn;

    public Bitmap? Of(string cardId)
    {
        if (MinionToken.ArtInMemory(cardId) is { } art)
        {
            return art;
        }

        if (_awaiting.Add(cardId))
        {
            AwaitAsync(cardId).Forget("Token art");
        }

        return null;
    }

    private async Task AwaitAsync(string cardId)
    {
        var art = await MinionToken.ArtArrival(cardId);
        _awaiting.Remove(cardId);
        _undrawn |= art is not null && draws(cardId);
        if (_undrawn && _awaiting.Count > 0)
        {
            await Task.Delay(Hold);
        }

        if (_undrawn)
        {
            _undrawn = false;
            // Posted: art already on disk completes the task at once, inside the render pass that asked for it.
            Dispatcher.UIThread.Post(owner.InvalidateVisual, DispatcherPriority.Background);
        }
    }
}
