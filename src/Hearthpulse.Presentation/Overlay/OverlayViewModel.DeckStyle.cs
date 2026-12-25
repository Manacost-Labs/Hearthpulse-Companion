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
    private string? _playerHeroId;
    private int _deckLeftCount;
    private bool _showDeckCount;
    private bool _showOpponentCounts;
    private string _deckTip = string.Empty;

    public DeckStyle DeckStyle
    {
        get => _deckStyle;
        private set
        {
            if (Set(ref _deckStyle, value))
            {
                Raise(nameof(DeckAsList));
                Raise(nameof(DeckAsTiles));
                Raise(nameof(DeckAsCapsules));
                Raise(nameof(SecretsOnPlate));
                Raise(nameof(ShowLikelyDeckCoreNote));
            }
        }
    }

    public bool DeckAsList => DeckStyle == DeckStyle.List;

    public bool DeckAsTiles => DeckStyle == DeckStyle.Tiles;

    public bool DeckAsCapsules => DeckStyle == DeckStyle.Capsules;

    /// <summary>The opponent's Secrets stand on a panel; beside the capsules they are rings on the board.</summary>
    public bool SecretsOnPlate => !DeckAsCapsules;

    /// <summary>The number of the player's deck on its stack: the capsules have no header or footer to say it.</summary>
    public bool ShowDeckCount { get => _showDeckCount; private set => Set(ref _showDeckCount, value); }

    /// <summary>The numbers of the opponent's deck and hand beside them, with the capsules.</summary>
    public bool ShowOpponentCounts { get => _showOpponentCounts; private set => Set(ref _showOpponentCounts, value); }

    private void UpdateDeckCounts()
    {
        ShowDeckCount = DeckAsCapsules && ShowConstructed;
        ShowOpponentCounts = DeckAsCapsules && ShowOpponent;
    }

    /// <summary>The player's hero, for the portrait over the tiles.</summary>
    public string? PlayerHeroId { get => _playerHeroId; private set => Set(ref _playerHeroId, value); }

    /// <summary>The cards left in the player's deck.</summary>
    public int DeckLeft { get => _deckLeftCount; private set => Set(ref _deckLeftCount, value); }

    /// <summary>The deck's whole name and its record, for the looks that have no room for them.</summary>
    public string DeckTip { get => _deckTip; private set => Set(ref _deckTip, value); }

    /// <summary>Takes the look from the settings: on every update, and at once for the preview in Settings.</summary>
    public void FollowDeckStyle(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        DeckStyle = settings.DeckStyle;
    }
}
