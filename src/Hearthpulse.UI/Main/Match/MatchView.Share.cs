using Avalonia.Interactivity;
using Hearthpulse.UI.Main.Share;

namespace Hearthpulse.UI.Main.Match;

/// <summary>"Deck image" on the Decks tab (proposal C1); the final board's picture is in the head's "Share".</summary>
public partial class MatchView
{
    private void OnDeckImage(object? sender, RoutedEventArgs e)
    {
        if (_model?.DeckShare() is { } share)
        {
            ShareWindow.Open(this, share);
        }
    }
}
