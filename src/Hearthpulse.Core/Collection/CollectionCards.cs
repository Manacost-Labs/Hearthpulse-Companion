using System.Text;
using Hearthpulse.Core.CardPool;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Core.Collection;

/// <summary>Which cards the card browser shows by the copies owned.</summary>
public enum CardOwnership
{
    All,

    /// <summary>At least one copy.</summary>
    Owned,

    /// <summary>Fewer copies than a deck holds: none, or one of two (owner, 2026-12-21).</summary>
    Missing,
}

/// <summary>The format the card browser shows, as the sets tab filters: Standard, Wild (Standard too), All (Classic too).</summary>
public enum CollectionFormat
{
    Standard,
    Wild,
    All,
}

/// <summary>
/// One collectible card of the card browser with the copies the collection holds of it. The printings the card data joins
/// (<see cref="CardDb.Printings"/>) count together, as a deck counts them (<see cref="DeckCost"/>).
/// </summary>
/// <param name="Card">The printing shown.</param>
/// <param name="Classes">Every class of a multi-class card, else its own class (NEUTRAL for a neutral card).</param>
/// <param name="Group">The format group of its set.</param>
/// <param name="Owned">Copies of any finish of it and of its joined printings.</param>
/// <param name="Limit">Copies a deck holds: one of a legendary, else two.</param>
/// <param name="DustEach">Dust to craft one copy (the cheapest printing that can be crafted); null when none can be.</param>
/// <param name="CraftUncertain">The game also hands that printing out (<c>howToEarn</c>): it may not be craftable now.</param>
/// <param name="Printing">The first id of its printings: cards that share it are filled by the same copies.</param>
public sealed record CollectionCard(
    Card Card, IReadOnlyList<string> Classes, SetGroup Group, int Owned, int Limit, int? DustEach, bool CraftUncertain, string Printing)
{
    /// <summary>Owned copies a deck can use: up to <see cref="Limit"/>.</summary>
    public int Have => Math.Clamp(Owned, 0, Limit);

    public bool IsOwned => Owned > 0;
}

/// <summary>What the card browser shows; a part left null or empty lets every card through.</summary>
public sealed record CollectionCardQuery
{
    public CardOwnership Ownership { get; init; }

    public CollectionFormat Format { get; init; } = CollectionFormat.All;

    /// <summary>A class key ("MAGE", "NEUTRAL"): a multi-class card is found under each of its classes.</summary>
    public string? Class { get; init; }

    public string? Set { get; init; }

    /// <summary>Mana cost 0..6, or <see cref="CollectionCards.CostOrMore"/> for that or more.</summary>
    public int? Cost { get; init; }

    public string? Rarity { get; init; }

    /// <summary>Words of a card name in any language the browser knows; every word must be found.</summary>
    public string Search { get; init; } = string.Empty;
}

/// <summary>The sum of a selection of the card browser.</summary>
/// <param name="Cards">Cards in the selection.</param>
/// <param name="CardsOwned">Of them, cards with a copy.</param>
/// <param name="DustToComplete">Dust to craft every missing copy that can be crafted; cards that share printings count once.</param>
/// <param name="DustEstimated">A missing card that can be crafted is also handed out by the game: it may not be craftable now.</param>
/// <param name="UncraftableMissing">Missing copies no dust buys.</param>
public sealed record CollectionCardSum(int Cards, int CardsOwned, long DustToComplete, bool DustEstimated, int UncraftableMissing);

/// <summary>
/// Every collectible card of the card data with the copies a collection holds of it, for the card browser of the
/// Collection page (docs/collection-page.md, "Cards"): built once per collection and card data, then filtered and summed
/// as the player picks. Hero skins and the hidden old Core printings are left out, as the sets tab leaves them. Pure.
/// </summary>
public sealed class CollectionCards
{
    /// <summary>The <see cref="CollectionCardQuery.Cost"/> that stands for this cost or more.</summary>
    public const int CostOrMore = 7;

    private static readonly HashSet<string> NotCards = new(StringComparer.Ordinal) { "HERO_SKINS", "CORE_HIDDEN" };

    // The classes in the order of the game's collection; neutral cards come after them.
    private static readonly string[] ClassOrder =
        ["DEATHKNIGHT", "DEMONHUNTER", "DRUID", "HUNTER", "MAGE", "PALADIN", "PRIEST", "ROGUE", "SHAMAN", "WARLOCK", "WARRIOR"];

    private readonly string[] _search;

    private CollectionCards(IReadOnlyList<CollectionCard> all, string[] search)
    {
        All = all;
        _search = search;
    }

    public static CollectionCards Empty { get; } = new([], []);

    /// <summary>Every card, by class in the game's order (neutral last), then cost, then name.</summary>
    public IReadOnlyList<CollectionCard> All { get; }

    /// <summary>
    /// Counts the collection's copies of every collectible card. <paramref name="otherNames"/>: the cards' names in other
    /// languages by card id, found by the search too. <paramref name="standardSets"/> null: <c>CardPoolTables.StandardSets</c>.
    /// </summary>
    public static CollectionCards Build(
        CardCollection collection, CardDb cards, IEnumerable<IReadOnlyDictionary<string, string>>? otherNames = null,
        IReadOnlySet<string>? standardSets = null)
    {
        ArgumentNullException.ThrowIfNull(collection);
        ArgumentNullException.ThrowIfNull(cards);
        var standard = standardSets ?? CardPoolTables.StandardSets;
        var all = cards.All
            .Where(c => c.Collectible && c.Set.Length > 0 && !NotCards.Contains(c.Set))
            .Select(card => Count(card, cards.Printings(card), collection, standard))
            .OrderBy(c => ClassRank(c.Classes[0]))
            .ThenBy(c => c.Card.Cost)
            .ThenBy(c => c.Card.Name, StringComparer.InvariantCultureIgnoreCase)
            .ThenBy(c => c.Card.Id, StringComparer.Ordinal)
            .ToList();
        return new CollectionCards(all, SearchKeys(all, otherNames));
    }

    /// <summary>The same cards, found by their names in <paramref name="otherNames"/> too.</summary>
    public CollectionCards WithNames(IEnumerable<IReadOnlyDictionary<string, string>> otherNames) => new(All, SearchKeys(All, otherNames));

    /// <summary>The cards <paramref name="query"/> lets through, in <see cref="All"/>'s order.</summary>
    public IReadOnlyList<CollectionCard> Find(CollectionCardQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var words = SearchKey(query.Search).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var found = new List<CollectionCard>();
        for (var i = 0; i < All.Count; i++)
        {
            var card = All[i];
            if (Fits(card, query) && words.All(word => _search[i].Contains(word, StringComparison.Ordinal)))
            {
                found.Add(card);
            }
        }

        return found;
    }

    /// <summary>The cards and copies of a selection, and the dust its missing copies cost.</summary>
    public static CollectionCardSum Sum(IEnumerable<CollectionCard> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        int count = 0, owned = 0, uncraftable = 0;
        long dust = 0;
        var estimated = false;
        var counted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var card in cards)
        {
            count++;
            owned += card.IsOwned ? 1 : 0;
            var missing = card.Limit - card.Have;
            if (missing == 0 || !counted.Add(card.Printing))
            {
                continue;
            }

            if (card.DustEach is { } each)
            {
                dust += (long)missing * each;
                estimated |= card.CraftUncertain;
            }
            else
            {
                uncraftable += missing;
            }
        }

        return new CollectionCardSum(count, owned, dust, estimated, uncraftable);
    }

    /// <summary>Lower case, "ё" as "е", letters and digits only, words split by single spaces.</summary>
    public static string SearchKey(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var key = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch))
            {
                var lower = char.ToLowerInvariant(ch);
                key.Append(lower == 'ё' ? 'е' : lower);
            }
            else if (char.IsWhiteSpace(ch) && key.Length > 0 && key[^1] != ' ')
            {
                key.Append(' ');
            }
        }

        return key.ToString().TrimEnd();
    }

    private static CollectionCard Count(Card card, IReadOnlyList<Card> printings, CardCollection collection, IReadOnlySet<string> standard)
    {
        var owned = printings.Sum(p => (long)Math.Max(collection.Owned(p.Id).Total, 0));
        // The cheapest printing that can be crafted; among equals, one the game is not known to hand out (as DeckCost).
        var craft = printings
            .Select(p => (Card: p, Dust: DeckCost.CraftCost(p)))
            .Where(p => p.Dust is not null)
            .OrderBy(p => p.Dust).ThenBy(p => p.Card.HasHowToEarn)
            .FirstOrDefault();
        IReadOnlyList<string> classes = card.Classes.Count > 0 ? card.Classes
            : card.CardClass.Length > 0 ? [card.CardClass]
            : ["NEUTRAL"];
        var group = card.Set == "VANILLA" ? SetGroup.Classic : standard.Contains(card.Set) ? SetGroup.Standard : SetGroup.Wild;
        return new CollectionCard(card, classes, group, (int)Math.Min(owned, CollectionLimits.MaxCopies),
            printings.Any(p => p.IsLegendary) ? 1 : 2, craft.Dust, craft.Dust is not null && craft.Card.HasHowToEarn, printings[0].Id);
    }

    private static bool Fits(CollectionCard card, CollectionCardQuery query) =>
        query.Ownership switch
        {
            CardOwnership.Owned => card.IsOwned,
            CardOwnership.Missing => card.Have < card.Limit,
            _ => true,
        }
        && query.Format switch
        {
            CollectionFormat.Standard => card.Group == SetGroup.Standard,
            CollectionFormat.Wild => card.Group is SetGroup.Standard or SetGroup.Wild,
            _ => true,
        }
        && (string.IsNullOrEmpty(query.Class) || card.Classes.Contains(query.Class, StringComparer.Ordinal))
        && (string.IsNullOrEmpty(query.Set) || card.Card.Set == query.Set)
        && (string.IsNullOrEmpty(query.Rarity) || card.Card.Rarity == query.Rarity)
        && query.Cost switch
        {
            null => true,
            >= CostOrMore => card.Card.Cost >= CostOrMore,
            var cost => card.Card.Cost == cost,
        };

    private static int ClassRank(string cardClass) => Array.IndexOf(ClassOrder, cardClass) is var i and >= 0 ? i : ClassOrder.Length;

    private static string[] SearchKeys(IReadOnlyList<CollectionCard> cards, IEnumerable<IReadOnlyDictionary<string, string>>? otherNames)
    {
        var names = otherNames?.ToList() ?? [];
        var keys = new string[cards.Count];
        var parts = new List<string>(names.Count + 1);
        for (var i = 0; i < cards.Count; i++)
        {
            var card = cards[i].Card;
            parts.Clear();
            parts.Add(SearchKey(card.Name));
            foreach (var other in names)
            {
                if (other.TryGetValue(card.Id, out var name) && !string.Equals(name, card.Name, StringComparison.Ordinal))
                {
                    parts.Add(SearchKey(name));
                }
            }

            // A line per name: a query's word is never found across two of them.
            keys[i] = string.Join('\n', parts);
        }

        return keys;
    }
}
