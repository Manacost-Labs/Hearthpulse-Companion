using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Secrets;

namespace Hearthpulse.Core.Tracking;

/// <summary>
/// The render group <c>decklooks</c>: the card lists in an ordinary ranked game. A deck of 30 with six cards out, six cards
/// of the opponent's and their Secrets; <see cref="ConstructedStressScene"/> has the longest names. Made up, no kept log.
/// </summary>
public static class DeckLooksScene
{
    private static readonly (string CardId, int Left, int Total)[] Deck =
    [
        ("EX1_621", 1, 2), ("CS1_130", 2, 2), ("CS2_235", 1, 2), ("CS1_129", 0, 1), ("CS2_234", 2, 2), ("EX1_622", 1, 2), ("EX1_339", 0, 2),
        ("CORE_REV_308", 1, 2), ("CS1_112", 2, 2), ("TIME_045", 0, 2), ("SCH_517", 2, 2), ("EX1_591", 1, 2), ("CORE_EX1_197", 2, 2), ("CAP_805", 0, 1),
        ("WW_434", 0, 1), ("EX1_350", 1, 1), ("CATA_307", 1, 1), ("CS1_113", 0, 1),
    ];

    private static readonly (string CardId, int Count)[] Played =
        [("CS2_024", 2), ("CS2_023", 1), ("CORE_EX1_289", 1), ("CS2_029", 2), ("CATA_489", 1), ("CS2_032", 1)];

    /// <param name="cards">The card database; a card it does not know is left out.</param>
    /// <param name="deckName">The name the player gave the deck.</param>
    public static ConstructedView Build(CardDb cards, string deckName)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var left = Deck.Sum(c => c.Left);
        var deck = Deck.Where(c => cards.Get(c.CardId) is not null)
            .Select(c => new DeckCardRow(c.CardId, cards.NameOf(c.CardId), cards.Get(c.CardId)!.Cost, c.Left, c.Total, cards.Get(c.CardId)!.Rarity, (double)c.Left / left, false))
            .ToList();
        var played = Played.Where(c => cards.Get(c.CardId) is not null)
            .Select((c, i) => new PlayedCard(c.CardId, cards.NameOf(c.CardId), cards.Get(c.CardId)!.Cost, c.Count, i + 1, false) { FromDeck = c.Count })
            .ToList();
        return new ConstructedView(5, deckName, true, "HERO_09", "PRIEST", "HERO_08", "MAGE", null, deck, left, 4, played, [], 14, 3, 2, null, null)
        {
            Secrets = SecretsScene.Synthetic(cards)?.Secrets,
        };
    }
}
