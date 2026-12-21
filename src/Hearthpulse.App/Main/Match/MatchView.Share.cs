using System.Windows;
using Hearthpulse.App.Main.Share;

namespace Hearthpulse.App.Main.Match;

/// <summary>
/// The match page's share pictures: "Deck image" on the Decks tab (proposal C1) and the header's "Board", the final
/// board of a Battlegrounds game (owner, 2026-12-21).
/// </summary>
public partial class MatchView
{
    private void OnDeckImage(object sender, RoutedEventArgs e)
    {
        if (_model?.DeckShare() is { } share)
        {
            ShareWindow.Open(Window.GetWindow(this), share);
        }
    }

    private void OnBoardImage(object sender, RoutedEventArgs e)
    {
        if (_model?.BoardShare() is { } share)
        {
            ShareWindow.Open(Window.GetWindow(this), share);
        }
    }
}
