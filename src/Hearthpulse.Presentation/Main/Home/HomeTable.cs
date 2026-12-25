using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Home;
#else
namespace Hearthpulse.UI.Main.Home;
#endif

/// <summary>
/// A minion of a <c>BoardStrip</c>: how its token is drawn, its name, stats and keywords in words, and the same as a
/// screen reader says them ("Murloc, attack 4, health 3").
/// </summary>
public sealed record StripMinion(MinionFace Face, string Tip, string Spoken = "") : IImmutableView;

/// <summary>A card of a <c>CardStrip</c>: its art, its mana cost and its name.</summary>
public sealed record StripCard(string CardId, string Cost, string Name) : IImmutableView
{
    public string Spoken => Loc.F("Main.Home.Card.Spoken", Name, Cost);
}

/// <summary>
/// The table a game left, on Home and in History: the final board of a Battlegrounds game, the cards the player played in another one, or
/// one line saying that neither was saved. Never an empty row of frames.
/// </summary>
public sealed record HomeTable(IReadOnlyList<StripMinion> Minions, IReadOnlyList<StripCard> Cards, string More, string Missing) : IImmutableView
{
    /// <summary>The most minions a board holds.</summary>
    public const int BoardSize = 7;

    /// <summary>As many cards as a row has minions, less the room for "+N".</summary>
    public const int CardsShown = 6;

    /// <summary>Nothing to show and nothing to say.</summary>
    public static HomeTable Empty { get; } = new([], [], string.Empty, string.Empty);

    public bool HasMinions => Minions.Count > 0;

    public bool HasCards => Cards.Count > 0;

    /// <summary>The table in words, for a screen reader.</summary>
    public string Spoken => HasMinions ? string.Join(", ", Minions.Select(m => m.Tip))
        : HasCards ? string.Join(", ", Cards.Select(c => c.Name))
        : Missing;

    /// <summary>What the strip is to a screen reader: the board or the cards of <paramref name="game"/>, the game in words.</summary>
    public string TitleOf(string game) => Loc.F(HasMinions ? "Main.Home.Board.Spoken" : "Main.Home.Played.Spoken", game);

    public static HomeTable Of(GameRecord game, CardDb cards)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(cards);
        if (game.IsBattlegrounds)
        {
            return OfBoard(BattlegroundsStats.FinalBoard(game), cards);
        }

        // Each card once, in the order the player first played it.
        var played = GameCards.Turns(game.CardsPlayed).Select(p => p.CardId).Distinct(StringComparer.Ordinal)
            .Select(id => cards.Get(id)).OfType<Card>().ToList();
        return new HomeTable([], played.Take(CardsShown).Select(CardOf).ToList(),
            played.Count > CardsShown ? $"+{played.Count - CardsShown}" : string.Empty,
            played.Count > 0 ? string.Empty : Loc.T("Main.Home.NoCards"));
    }

    public static HomeTable OfBoard(IEnumerable<BgBoardMinion> board, CardDb cards)
    {
        var minions = board.Take(BoardSize).Select(m => MinionOf(m, cards)).ToList();
        return new HomeTable(minions, [], string.Empty, minions.Count > 0 ? string.Empty : Loc.T("Stats.Bg.NoBoard"));
    }

    /// <summary>The cards a deck is known by: its legendaries, then its priciest cards, by cost.</summary>
    public static IReadOnlyList<StripCard> KnownBy(IEnumerable<Card> deck) =>
        deck.OrderByDescending(c => c.IsLegendary).ThenByDescending(c => c.Cost).ThenBy(c => c.Name, StringComparer.Ordinal)
            .Take(CardsShown)
            .OrderBy(c => c.Cost).ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(CardOf).ToList();

    public static StripCard CardOf(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        return new StripCard(card.Id, card.Cost.ToString(CultureInfo.CurrentCulture), card.Name);
    }

    private static StripMinion MinionOf(BgBoardMinion minion, CardDb cards)
    {
        var face = MinionFaces.Build(cards, minion.CardId, minion.Attack, minion.Health, minion.Golden, minion.Marks);
        var name = cards.NameOf(minion.CardId);
        if (minion.Golden)
        {
            name = Loc.F("Match.Round.Golden", name);
        }

        var marks = MinionFaces.TagsOf(minion.Marks).Select(MainViewModel.Keyword).Union(face.Decorations(), StringComparer.Ordinal).ToList();
        return new StripMinion(face, string.Join(" · ", [name, $"{minion.Attack}/{minion.Health}", .. marks]),
            string.Join(", ", [Loc.F("Main.Home.Minion.Spoken", name, minion.Attack, minion.Health), .. marks]));
    }
}
