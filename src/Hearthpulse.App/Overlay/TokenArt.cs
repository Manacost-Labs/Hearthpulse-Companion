using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// The card art an element draws by itself: what CardArt holds in memory, else null, and then the art is asked for once per
/// card and the element draws again when it arrives and <paramref name="draws"/> says the card is still on it. UI thread
/// only. Same as the Avalonia TokenArt.
/// </summary>
internal sealed class TokenArt(FrameworkElement owner, Func<string, bool> draws)
{
    /// <summary>The cards whose art the element waits for, so a redraw meanwhile does not ask again.</summary>
    private readonly HashSet<string> _awaiting = [];

    /// <summary>How long arrived art waits for the rest of the element's: a strip redraws whole, and Home's first show brings dozens.</summary>
    private static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(100);

    private bool _undrawn;

    /// <param name="prepare">What to do with art that had to be waited for before the element draws.</param>
    public ImageSource? Of(string cardId, Func<ImageSource, Task>? prepare = null)
    {
        if (MinionToken.ArtInMemory(cardId) is { } art)
        {
            return art;
        }

        if (_awaiting.Add(cardId))
        {
            AwaitAsync(cardId, prepare).Forget("Token art");
        }

        return null;
    }

    private async Task AwaitAsync(string cardId, Func<ImageSource, Task>? prepare)
    {
        var art = await MinionToken.ArtArrival(cardId);
        if (art is not null && prepare is not null && draws(cardId))
        {
            await prepare(art);
        }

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
            _ = owner.Dispatcher.InvokeAsync(owner.InvalidateVisual, DispatcherPriority.Background);
        }
    }
}
