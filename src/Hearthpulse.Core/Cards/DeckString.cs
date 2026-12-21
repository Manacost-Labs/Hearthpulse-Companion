using Hearthpulse.Core.Localization;
using ManacostLabs.Deckstrings;

namespace Hearthpulse.Core.Cards;

public sealed record DeckDefinition(string Name, long DeckId, string Code, string Format, IReadOnlyList<int> HeroDbfIds, IReadOnlyDictionary<int, int> Cards)
{
    public int CardCount => Cards.Values.Sum();

    /// <summary>
    /// The cards of the code's sideboards (E.T.C.'s band, Zilliax's modules), copies by DBF id over all owners; empty
    /// for a code without one. Not part of <see cref="Cards"/> or <see cref="CardCount"/>.
    /// </summary>
    public IReadOnlyDictionary<int, int> Sideboard { get; init; } = new Dictionary<int, int>();

    /// <summary>The code says it has sideboards, but they could not be read: <see cref="Sideboard"/> is not the whole of them.</summary>
    public bool SideboardUnread { get; init; }
}

/// <summary>Blizzard deck codes, read and written by ManacostLabs.Deckstrings.</summary>
public static class DeckString
{
    /// <summary>A longer code is not searched for a start that reads; a real one has a few hundred characters at most.</summary>
    private const int MaxSalvagedLength = 1024;

    /// <summary>
    /// The deck of a code (surrounding white space ignored), or null when it does not read. Beyond the package's rules,
    /// what older readers took still reads: white space inside the base64, a deck that names no hero (none is made up),
    /// bytes after a whole deck (ignored) and a sideboard tail that does not read (the deck is kept,
    /// <see cref="DeckDefinition.SideboardUnread"/> is set).
    /// </summary>
    public static DeckDefinition? TryDecode(string code, string name = "", long deckId = 0)
    {
        var trimmed = code.Trim();
        try
        {
            return Definition(Deckstrings.Decode(trimmed), name, deckId, trimmed, sideboardUnread: false);
        }
        catch (DeckstringException ex) when (ex.ErrorCode is not (DeckstringErrorCodes.InvalidInput or DeckstringErrorCodes.InvalidReserved
            or DeckstringErrorCodes.UnsupportedVersion or DeckstringErrorCodes.UnsupportedFormat))
        {
            // Past the header: a shorter start of the code may still read.
            return ReadableStart(trimmed, name, deckId);
        }
        catch (DeckstringException)
        {
            return null;
        }
    }

    /// <summary>The default hero card of a class (<c>PRIEST</c> → <c>HERO_09</c>), the hero a deck code names.</summary>
    public static string? ClassHero(string? playerClass) => playerClass?.ToUpperInvariant() switch
    {
        "WARRIOR" => "HERO_01",
        "SHAMAN" => "HERO_02",
        "ROGUE" => "HERO_03",
        "PALADIN" => "HERO_04",
        "HUNTER" => "HERO_05",
        "DRUID" => "HERO_06",
        "WARLOCK" => "HERO_07",
        "MAGE" => "HERO_08",
        "PRIEST" => "HERO_09",
        "DEMONHUNTER" => "HERO_10",
        "DEATHKNIGHT" => "HERO_11",
        _ => null,
    };

    /// <summary>
    /// The deck code of a list of cards (card id → copies) for a class, as the game writes it: the format (Wild for a
    /// name other than Standard, Classic or Twist), the class's default hero, the cards sorted by dbf id, no sideboards.
    /// Null when a card or the hero is not in <paramref name="cards"/>, a card has no copies, or the list is empty.
    /// </summary>
    public static string? Encode(IReadOnlyDictionary<string, int> deck, string playerClass, string format, CardDb cards)
    {
        if (deck.Count == 0 || cards.Get(ClassHero(playerClass)) is not { DbfId: > 0 } hero)
        {
            return null;
        }

        var written = new Deck
        {
            Format = format switch
            {
                "Standard" => DeckFormat.Standard,
                "Classic" => DeckFormat.Classic,
                "Twist" => DeckFormat.Twist,
                _ => DeckFormat.Wild,
            },
        };
        written.Heroes.Add(hero.DbfId);
        foreach (var (id, copies) in deck)
        {
            if (copies <= 0 || cards.Get(id) is not { DbfId: > 0 } card)
            {
                return null;
            }

            written.Cards.Add(new DeckCard(card.DbfId, copies));
        }

        try
        {
            return Deckstrings.Encode(written);
        }
        catch (DeckstringException)
        {
            // Two card ids of one dbf id: the package writes no card twice.
            return null;
        }
    }

    /// <summary>
    /// A code the package refuses as a whole, read from its longest start that reads: all of it when only white space
    /// inside the base64 was in the way. A start that stops short leaves the sideboard unread, unless what follows it
    /// only trails a whole deck. Null when no start reads.
    /// </summary>
    private static DeckDefinition? ReadableStart(string code, string name, long deckId)
    {
        if (code.Length > MaxSalvagedLength)
        {
            return null;
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(code);
        }
        catch (FormatException)
        {
            return null;
        }

        // The package reads no deck without a hero: it gets one to read by, left out of the answer.
        var noHero = bytes is [0, 1, _, 0, ..];
        if (noHero)
        {
            bytes = [.. bytes[..3], 1, 1, .. bytes[4..]];
        }

        string? wholeError = null;
        for (var length = bytes.Length; length > 0; length--)
        {
            try
            {
                var deck = Deckstrings.Decode(Convert.ToBase64String(bytes, 0, length));
                var unread = length < bytes.Length && wholeError != DeckstringErrorCodes.TrailingData;
                var definition = Definition(deck, name, deckId, code, unread);
                return noHero ? definition with { HeroDbfIds = [] } : definition;
            }
            catch (DeckstringException ex)
            {
                wholeError ??= ex.ErrorCode;
            }
        }

        return null;
    }

    private static DeckDefinition Definition(Deck deck, string name, long deckId, string code, bool sideboardUnread)
    {
        // The order the game lists them in, as before the package: one copy, two copies, then the rest, each by dbf id.
        var cards = new Dictionary<int, int>();
        foreach (var card in deck.Cards.OrderBy(c => Math.Min(c.Count, 3)))
        {
            cards[card.DbfId] = card.Count;
        }

        var sideboard = new Dictionary<int, int>();
        foreach (var card in deck.SideboardCards)
        {
            sideboard[card.DbfId] = sideboard.GetValueOrDefault(card.DbfId) + card.Count;
        }

        var format = deck.Format switch
        {
            DeckFormat.Wild => "Wild",
            DeckFormat.Standard => "Standard",
            DeckFormat.Classic => "Classic",
            DeckFormat.Twist => "Twist",
            _ => "Unknown",
        };
        return new DeckDefinition(name, deckId, code, format, [.. deck.Heroes], cards) { Sideboard = sideboard, SideboardUnread = sideboardUnread };
    }
}

/// <summary>Battlegrounds tribes: TAG_RACE ids and display names.</summary>
public static class Races
{
    public static readonly IReadOnlyDictionary<int, string> ById = new Dictionary<int, string>
    {
        [11] = "UNDEAD", [14] = "MURLOC", [15] = "DEMON", [17] = "MECHANICAL", [18] = "ELEMENTAL",
        [20] = "BEAST", [23] = "PIRATE", [24] = "DRAGON", [26] = "ALL", [43] = "QUILBOAR",
        [92] = "NAGA", [126] = "ABERRATION",
    };

    private static readonly Dictionary<string, (string En, string It)> Names = new()
    {
        ["BEAST"] = ("Beast", "Bestia"),
        ["DEMON"] = ("Demon", "Demone"),
        ["DRAGON"] = ("Dragon", "Drago"),
        ["ELEMENTAL"] = ("Elemental", "Elementale"),
        ["MECHANICAL"] = ("Mech", "Robot"),
        ["MURLOC"] = ("Murloc", "Murloc"),
        ["NAGA"] = ("Naga", "Naga"),
        ["PIRATE"] = ("Pirate", "Pirata"),
        ["QUILBOAR"] = ("Quilboar", "Verrospino"),
        ["UNDEAD"] = ("Undead", "Non Morto"),
        ["ABERRATION"] = ("Aberration", "Aberrazione"),
        ["ALL"] = ("All", "Tutti"),
    };

    /// <summary>
    /// The tribe's name: Italian for Italian card data, else in the interface language (the card data has no tribe
    /// names, so they live in the string tables).
    /// </summary>
    public static string Display(string race, string locale)
    {
        if (!Names.TryGetValue(race, out var names))
        {
            return race.Length > 1 ? race[0] + race[1..].ToLowerInvariant() : race;
        }

        return locale.StartsWith("it", StringComparison.OrdinalIgnoreCase) ? names.It : Loc.Or("Core.Tribe." + race, names.En);
    }
}
