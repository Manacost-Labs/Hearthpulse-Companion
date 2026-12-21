using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;

namespace Hearthpulse.Core.Stats;

/// <summary>
/// A made-up Mage deck with 80 made-up games for the UI render check (<c>--render-ui</c>, group <c>decks</c>): the deck
/// page's card tables with mulligans, draws and plays to show, some cards well above or below the deck, some drawn too
/// rarely to judge. The cards are picked from the loaded card data so their names are real; the games come from a fixed
/// sequence, so every render shows the same numbers. Nobody's games.
/// </summary>
public static class DeckCardsScene
{
    /// <summary>The games of the scene.</summary>
    public const int Games = 80;

    private const string HeroClass = "MAGE";

    // The deck: thirteen cards in twos, then four singles. Costs are what the scene looks for in the card data.
    private static readonly int[] Costs = [1, 1, 2, 2, 3, 3, 3, 4, 4, 4, 5, 5, 6, 7, 3, 2, 4];
    private const int Twos = 13;

    // How much the card being drawn moves a game's chance to win. The two cards after the twos (13 and 14) hide at the bottom of
    // the deck in nine games of ten: drawn too rarely to judge.
    private static readonly double[] Effect = [0.25, 0.18, 0, -0.06, 0, -0.28, 0.08, 0, -0.1, 0, -0.2, 0, 0, 0, 0, 0.06, 0];
    private static readonly int[] Hidden = [13, 14];
    private static readonly string[] Opponents = ["WARRIOR", "PRIEST", "HUNTER", "ROGUE", "SHAMAN", "DRUID"];

    /// <summary>
    /// The page of the made-up deck, or null when the card data lacks the cards for it. <paramref name="count"/> games from
    /// the start of the sequence; without <paramref name="cardData"/> they carry no mulligan, draws or plays.
    /// </summary>
    public static DeckFamily? Build(CardDb cards, int count = Games, bool cardData = true)
    {
        var pool = cards.All
            .Where(c => c.Collectible && c.CardClass is HeroClass or "NEUTRAL" && c.Type is "MINION" or "SPELL" && c.DbfId > 0)
            .OrderByDescending(c => c.DbfId)
            .ToList();
        var deck = new List<Card>(Costs.Length);
        for (var i = 0; i < Costs.Length; i++)
        {
            var wanted = Costs[i];
            // A legendary comes once: the twos never take one.
            var card = pool.FirstOrDefault(c => c.Cost == wanted && !deck.Contains(c) && (i >= Twos || c.Rarity != "LEGENDARY"));
            if (card is null)
            {
                return null;
            }

            deck.Add(card);
        }

        var code = DeckString.Encode(deck.Select((c, i) => (c.Id, Copies: Copies(i))).ToDictionary(c => c.Id, c => c.Copies, StringComparer.Ordinal), HeroClass, "Standard", cards);
        if (code is null)
        {
            return null;
        }

        var random = new Sequence(68);
        var games = new List<GameRecord>(count);
        var start = new DateTime(2026, 11, 2, 18, 0, 0, DateTimeKind.Local);
        for (var g = 0; g < count; g++)
        {
            var game = Play(g, start.AddHours(g * 7), deck, code, random);
            games.Add(cardData ? game : game with { Mulligan = null, CardsDrawn = null, CardsPlayed = null });
        }

        return DeckFamilies.Build(DeckFamilies.Versions(games), []).FirstOrDefault();
    }

    private static int Copies(int card) => card < Twos ? 2 : 1;

    /// <summary>One game: a shuffled deck, a mulligan, a draw a turn, greedy plays by cost, a result that leans on the cards drawn.</summary>
    private static GameRecord Play(int game, DateTime started, List<Card> cards, string code, Sequence random)
    {
        var order = new List<int>();
        for (var card = 0; card < cards.Count; card++)
        {
            order.AddRange(Enumerable.Repeat(card, Copies(card)));
        }

        for (var i = order.Count - 1; i > 0; i--)
        {
            var j = (int)(random.Next() * (i + 1));
            (order[i], order[j]) = (order[j], order[i]);
        }

        var top = new List<int>(order);
        var bottom = new List<int>();
        foreach (var card in order)
        {
            if (Hidden.Contains(card) && random.Next() < 0.9)
            {
                bottom.Add(card);
                top.Remove(card);
            }
        }

        var shuffled = top.Concat(bottom).ToList();
        var goingFirst = game % 2 == 0;
        var hand = shuffled.Take(goingFirst ? 3 : 4).ToList();
        var rest = shuffled.Skip(hand.Count).ToList();
        var sentBack = hand.Select(_ => random.Next() < 0.3).ToList();
        var kept = hand.Where((_, i) => !sentBack[i]).ToList();
        var replaced = hand.Where((_, i) => sentBack[i]).ToList();
        var received = rest.Take(replaced.Count).ToList();
        rest = rest.Skip(replaced.Count).Concat(replaced).ToList();

        var turns = 5 + (int)(random.Next() * 6);
        var drawn = kept.Concat(received).Select(c => (Card: c, Turn: 0)).ToList();
        for (var turn = 1; turn <= turns && rest.Count > 0; turn++)
        {
            drawn.Add((rest[0], turn));
            rest.RemoveAt(0);
        }

        var chance = 0.5;
        foreach (var card in drawn.Select(d => d.Card).Distinct().Order())
        {
            chance += Effect[card];
        }

        var win = random.Next() < Math.Min(0.85, Math.Max(0.15, chance));

        // One mana more each turn: cheapest first, as much as fits.
        var played = new List<(int Card, int Turn)>();
        var waiting = new List<(int Card, int Turn)>(drawn);
        for (var turn = 1; turn <= turns; turn++)
        {
            var mana = Math.Min(10, turn);
            foreach (var entry in waiting.Where(d => d.Turn <= turn).OrderBy(d => cards[d.Card].Cost).ToList())
            {
                if (cards[entry.Card].Cost <= mana)
                {
                    mana -= cards[entry.Card].Cost;
                    played.Add((entry.Card, turn));
                    waiting.Remove(entry);
                }
            }
        }

        string Id(int index) => cards[index].Id;
        return new GameRecord
        {
            Key = $"deck-cards-scene-{game}",
            StartedAt = started,
            EndedAt = started.AddSeconds(turns * 50),
            Mode = "Ranked",
            GameType = "GT_RANKED",
            Format = "FT_STANDARD",
            Result = win ? "Win" : "Loss",
            PlayerClass = HeroClass,
            OpponentClass = Opponents[game * 5 % Opponents.Length],
            Turns = turns,
            WentFirst = goingFirst,
            DeckName = "Sample Mage",
            DeckCode = code,
            Mulligan = GameCards.MulliganJson(new MulliganFacts(hand.Select(Id).ToList(), replaced.Select(Id).ToList(), received.Select(Id).ToList())),
            CardsDrawn = GameCards.TurnsJson(drawn.Select(d => new CardTurn(Id(d.Card), d.Turn)).ToList()),
            CardsPlayed = GameCards.TurnsJson(played.Select(p => new CardTurn(Id(p.Card), p.Turn)).ToList()),
        };
    }

    /// <summary>A fixed pseudo-random sequence (a linear congruential generator): the same games on every machine and runtime.</summary>
    private sealed class Sequence(uint seed)
    {
        private uint _state = seed;

        /// <summary>The next number in [0, 1).</summary>
        public double Next()
        {
            _state = unchecked((_state * 1664525u) + 1013904223u);
            return (_state >> 8) / (double)(1 << 24);
        }
    }
}
