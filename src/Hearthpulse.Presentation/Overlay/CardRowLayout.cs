using System.Globalization;
using Hearthpulse.Core;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// One card of an overlay list, whichever list it is: the player's deck, the opponent's cards, the likely deck, the Arena
/// picks. <c>CardRow</c> of both UIs draws it in the look the player chose (<see cref="DeckStyle"/>).
/// </summary>
public interface ICardRow : IImmutableView
{
    string CardId { get; }

    string Name { get; }

    int Cost { get; }

    string Rarity { get; }

    /// <summary>Copies the row speaks of: left in the deck, played, picked.</summary>
    int Copies { get; }

    /// <summary>What stands in place of the copies ("1/2" of the likely deck), or empty.</summary>
    string Mark => string.Empty;

    /// <summary>No copy is left: the row goes out in its place.</summary>
    bool Gone => false;

    /// <summary>The card was made during the game.</summary>
    bool Created => false;

    /// <summary>The copies have just moved: the row flashes once.</summary>
    bool Changed => false;

    /// <summary>A number of the row's own beside the copies (the draw chance, the Arena score), or empty.</summary>
    string Note => string.Empty;

    /// <summary>The theme brush of <see cref="Note"/>.</summary>
    string NoteKey => "Muted";

    /// <summary>The line under the card's picture when the row is under the mouse, or null.</summary>
    string? Tip => null;
}

/// <summary>Where the parts of a card row stand, in units of the row.</summary>
/// <param name="Bar">The width of the rarity bar at the left end.</param>
/// <param name="NoteRight">The right edge of the row's own number.</param>
/// <param name="Count">The box of the copies; no width when the row shows none.</param>
/// <param name="Gem">The rarity gem's width; 0 without one.</param>
public readonly record struct CardRowPlan(
    double Bar, double CostX, double CostSize, double NameX, double NameWidth, double NameSize, double ArtX, double ArtWidth,
    double NoteRight, (double X, double Y, double Width, double Height) Count, double CountSize, double GemX, double Gem);

/// <summary>
/// The geometry of a card list in each look, the same in both UIs: how high a row is, how rows give up height when a long
/// deck would run off the screen, where the parts of a row stand and how a long name is set. A name is never cut: it takes a
/// second line, a little smaller, or shrinks.
/// </summary>
public static class CardRowLayout
{
    /// <summary>The width of a list; on a screen where End Turn leaves less room beside it, down to <see cref="MinWidth"/>.</summary>
    public const double Width = 260;

    /// <inheritdoc cref="Width"/>
    public const double MinWidth = 184;

    /// <summary>The least height of a row; a list that needs less scrolls.</summary>
    public const double MinHeight = 20;

    /// <summary>The rarity edge round a capsule.</summary>
    public const double CapsuleEdge = 2;

    /// <summary>How long a row whose copies moved stays lit.</summary>
    public static readonly TimeSpan Flash = TimeSpan.FromSeconds(1.4);

    /// <summary>A row's height with nothing in its way.</summary>
    public static double Height(DeckStyle style, bool compact) => (style, compact) switch
    {
        (DeckStyle.Capsules, false) => 40,
        (DeckStyle.Capsules, true) => 24,
        (_, false) => 34,
        _ => MinHeight,
    };

    /// <summary>The line between two rows; the capsules carry their own edge.</summary>
    public static double Gap(DeckStyle style) => style == DeckStyle.List ? 1 : 0;

    /// <summary>The height every row takes when <paramref name="count"/> of them have <paramref name="room"/> to stand in.</summary>
    public static double Fit(DeckStyle style, bool compact, int count, double room)
    {
        var nominal = Height(style, compact);
        return count <= 0 || double.IsInfinity(room) ? nominal : Math.Clamp((room / count) - Gap(style), Math.Min(MinHeight, nominal), nominal);
    }

    /// <summary>The text of the copies box: the list always says how many, the other looks only when there is more than one.</summary>
    public static string CountText(ICardRow row, DeckStyle style)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Mark.Length > 0)
        {
            return row.Mark;
        }

        if (style != DeckStyle.List)
        {
            return row.Copies > 1 ? row.Copies.ToString(CultureInfo.CurrentCulture) : string.Empty;
        }

        return row is { Rarity: "LEGENDARY", Copies: 1 } ? "★" : row.Copies.ToString(CultureInfo.CurrentCulture);
    }

    /// <summary>The theme brush of the name and the copies: a card that is out is faint, even a legendary.</summary>
    public static string InkKey(ICardRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Gone ? "Faint" : row.Rarity == "LEGENDARY" ? "RarityLegendary" : "Text";
    }

    /// <summary>The theme brush of the rarity: the bar, the gem, the capsule's edge.</summary>
    public static string RarityKey(ICardRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Rarity switch
        {
            "RARE" => "RarityRare",
            "EPIC" => "RarityEpic",
            "LEGENDARY" => "RarityLegendary",
            _ => "RarityCommon",
        };
    }

    /// <summary>The rarity gem of the tiles stands only on the cards that are not common.</summary>
    public static bool HasGem(ICardRow row, DeckStyle style)
    {
        ArgumentNullException.ThrowIfNull(row);
        return style == DeckStyle.Tiles && row.Rarity is ("RARE" or "EPIC" or "LEGENDARY");
    }

    /// <summary>Where the parts of a row <paramref name="width"/> x <paramref name="height"/> stand.</summary>
    /// <param name="left">The list is at the screen's left edge: a capsule is round at its right end.</param>
    /// <param name="countWidth">The width of the copies' text, 0 when there is none.</param>
    /// <param name="noteWidth">The width of the row's own number, 0 when there is none.</param>
    public static CardRowPlan Plan(DeckStyle style, bool left, double width, double height, double countWidth, double noteWidth, bool gem)
    {
        var body = style == DeckStyle.Capsules ? height - (2 * CapsuleEdge) : height;
        var full = style == DeckStyle.Capsules ? 36d : 34d;
        var k = Math.Min(1, body / full);
        var (cost, name, art) = style switch
        {
            DeckStyle.Capsules => (30d, 14.5, 170d),
            DeckStyle.Tiles => (27d, 14.5, 132d),
            _ => (25d, 14d, 92d),
        };
        var pad = style switch { DeckStyle.List => 4 + 9d, DeckStyle.Tiles => 8d, _ => left ? 8d : 4 + CapsuleEdge };
        var gap = 9 * k;
        var nameX = (pad * (style == DeckStyle.List ? 1 : k)) + (cost * k) + gap;
        var right = style switch { DeckStyle.List => 0d, DeckStyle.Tiles => 10d, _ => left ? 14d : 10d };
        var edge = width - right;

        var gemSize = gem ? 11 * k : 0;
        var gemX = edge - (gemSize * 0.86);
        if (gem)
        {
            edge -= (gemSize * 1.72) + (gap / 2);
        }

        var box = style == DeckStyle.List ? Math.Max(28, countWidth + 8)
            : countWidth <= 0 ? 0 : Math.Max(24 * k, countWidth + (10 * k));
        var boxHeight = style == DeckStyle.List ? height : 24 * k;
        var count = (edge - box, (height - boxHeight) / 2, box, boxHeight);
        var artRight = style == DeckStyle.List ? width - box : width;
        if (box > 0)
        {
            edge -= box;
        }

        var noteRight = edge - (gap / 2);
        if (noteWidth > 0)
        {
            edge = noteRight - noteWidth;
            artRight = style == DeckStyle.List ? Math.Min(artRight, edge - (gap / 2)) : artRight;
        }

        var artWidth = Math.Min(art * Math.Min(1, width / Width), Math.Max(0, artRight - nameX));
        return new CardRowPlan(style == DeckStyle.List ? 4 : 0, pad * (style == DeckStyle.List ? 1 : k), cost * k, nameX, Math.Max(20, edge - nameX - (gap / 2)),
            Math.Max(10, name * Math.Min(1, k * 1.15)), artRight - artWidth, artWidth, noteRight, count, 16 * Math.Min(1, k * 1.05), gemX, gemSize);
    }

    /// <summary>
    /// How a name is set in <paramref name="width"/> x <paramref name="height"/>: on one line at <paramref name="size"/> when
    /// it fits (or nearly), else on two a little smaller, whichever comes out larger. Never cut.
    /// </summary>
    /// <param name="measure">The width of a text at <paramref name="size"/>.</param>
    public static (string First, string Second, double Size) SetName(string name, double width, double height, double size, Func<string, double> measure)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(measure);
        var whole = measure(name);
        var one = whole <= width ? size : size * width / whole;
        if (one >= size * 0.93)
        {
            return (name, string.Empty, one);
        }

        var (first, second, longest) = (name, string.Empty, double.MaxValue);
        for (var at = name.IndexOf(' ', StringComparison.Ordinal); at > 0 && at < name.Length - 1; at = name.IndexOf(' ', at + 1))
        {
            var (head, tail) = (name[..at], name[(at + 1)..]);
            var wider = Math.Max(measure(head), measure(tail));
            if (wider < longest)
            {
                (first, second, longest) = (head, tail, wider);
            }
        }

        var two = Math.Min(Math.Min(size * 0.9, size * width / longest), (height - 2) / (2 * LineHeight));
        return second.Length > 0 && two > one ? (first, second, two) : (name, string.Empty, one);
    }

    /// <summary>The distance between a name's two lines, in shares of its size.</summary>
    public const double LineHeight = 1.1;
}
