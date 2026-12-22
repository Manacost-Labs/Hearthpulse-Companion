using Hearthpulse.Core;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>The look of the card lists (<see cref="AppSettings.DeckStyle"/>): one model of a row for every look, drawn by <c>CardRow</c>.</summary>
public sealed partial class OverlayViewModel
{
    private DeckStyle _deckStyle;

    public DeckStyle DeckStyle { get => _deckStyle; private set => Set(ref _deckStyle, value); }

    /// <summary>Takes the look from the settings: on every update, and at once for the preview in Settings.</summary>
    public void FollowDeckStyle(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        DeckStyle = settings.DeckStyle;
    }
}
