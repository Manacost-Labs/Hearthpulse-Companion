#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Overlay;
#endif
using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Tracking;
using Hearthpulse.Core.Updates;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

public sealed record GameRow(
    string When,
    string Mode,
    string HeroCardId,
    string Hero,
    string Result,
    string ResultKey,
    string Detail,
    string Rating,
    int RatingValue,
    string Key = "",
    string Line = "",
    string OpponentHeroCardId = "",
    string Opponent = "",
    string Rank = "",
    string Turns = "") : IImmutableView
{
    /// <summary>
    /// "·" between a game's facts, held to the fact before it by a no-break space: details that wrap (Avalonia's
    /// narrow rows) never start a line with it.
    /// </summary>
    public const string Separator = "\u00A0· ";

    /// <summary>The mode and the game's details on one line: "Battlegrounds · Tier 5 · 11 turns" (<see cref="Separator"/>).</summary>
    public string Summary => Detail.Length > 0 ? MainViewModel.Unbroken(Mode) + Separator + Detail : Mode;

    /// <summary>
    /// The line under the hero's name in the dense recent-games table: the mode and the deck ("Ranked · Big Shaman"), or
    /// the mode and the tavern tier; the opponent, rank and turns have their own cells. A row built without it falls
    /// back to <see cref="Summary"/>.
    /// </summary>
    public string Subtitle => Line.Length > 0 ? Line : Summary;

    /// <summary>The rating change in its own column of the dense table: "+25", or a muted "—" for a game without one.</summary>
    public string RatingCell => Rating.Length > 0 ? Rating : "—";

    /// <summary>The row to a screen reader and an agent: "Shudderwock, Win, today 21:40, Ranked · Big Shaman, +25".</summary>
    public string AccessibleName => RowText.Join(Hero, Result, When, Subtitle, Opponent, Rating);
}

public sealed record HeroRow(string CardId, string Name, int Games, string AveragePlace, double AverageValue, string Top4, string Wins, string Net, int NetValue, string Tier) : IImmutableView;

/// <summary>Caption rules the deck rows and the replay library's cards share.</summary>
internal static class RowText
{
    /// <summary>
    /// The name already says the class: "Warrior", "Priest 2" (a deck the player never named is named after its class), so
    /// the line under it leaves the class out. A longer word ("Priests of ...") is not the class.
    /// </summary>
    public static bool NameHasClass(string name, string className) =>
        className.Length > 0
        && name.StartsWith(className, StringComparison.CurrentCultureIgnoreCase)
        && (name.Length == className.Length || !char.IsLetter(name[className.Length]));

    /// <summary>A row read aloud: what its cells show, the empty ones left out.</summary>
    public static string Join(params IEnumerable<string> parts) => string.Join(", ", parts.Where(p => p.Length > 0));

    /// <summary>An action of a row: the words on its button, then the row ("Merge: Big Shaman"), so no two buttons share a name.</summary>
    public static string Action(string key, string row) => $"{Loc.T(key)}: {row}";
}

/// <summary>What identifies a row that opens a page, across a rebuild of its list: the focus finds its row by it.</summary>
internal static class RowKeys
{
    public static string? Of(object? row) => row switch
    {
        GameRow game => game.Key,
        Decks.DeckGameRow game => game.Key,
        Home.HomeGameRow game => game.Key,
        HomeDeck deck => deck.Key,
        Match.LibraryCard card => card.HistoryKey ?? card.FileName,
        _ => null,
    };
}

public sealed record StatTile(string Label, string Value, string Detail, int Sign = 0, int DetailSign = 0, bool Missing = false) : IImmutableView
{
    /// <summary>What the number counts, where its two lines do not say it all.</summary>
    public string? Tip { get; init; }
}
