#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>The Decks tab's card headers: each panel's count on the right of its title (owner, 2026-12-17).</summary>
public sealed partial class MatchViewModel
{
    /// <summary>The deck cards' header, right: "Drawn 14 · Played 9" (empty without a deck).</summary>
    public string LocalDeckSummary => _page?.LocalDeckSummary ?? string.Empty;

    /// <summary>The opponent cards' header, right: "11 cards revealed · 2 created".</summary>
    public string OpponentCardsSummary => _page?.OpponentCardsSummary ?? string.Empty;

    /// <summary>The likely deck's header, right: "Shown 6 of 30".</summary>
    public string OpponentPredictedSummary => _page?.OpponentPredictedSummary ?? string.Empty;

    private void RaiseDeckSummaries()
    {
        Raise(nameof(LocalDeckSummary));
        Raise(nameof(OpponentCardsSummary));
        Raise(nameof(OpponentPredictedSummary));
    }
}
