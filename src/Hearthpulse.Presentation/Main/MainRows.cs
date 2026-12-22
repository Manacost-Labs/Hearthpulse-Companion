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
        DeckRow deck => deck.Key,
        GameRow game => game.Key,
        Decks.DeckGameRow game => game.Key,
        Home.HomeGameRow game => game.Key,
        HomeDeck deck => deck.Key,
        Match.LibraryCard card => card.HistoryKey ?? card.FileName,
        _ => null,
    };
}

/// <summary>A deck in "Your decks": a family of versions or a single one (<see cref="Key"/> is the family key).</summary>
public sealed record DeckRow(
    string Key,
    string Name,
    string Class,
    int Games,
    string Record,
    string WinRate,
    double WinFraction,
    string LastPlayed,
    string? DeckCode,
    string Versions = "",
    string HeroCardId = "") : IImmutableView
{
    /// <summary>Too few games to tell: the win bar is faded.</summary>
    public bool Few => Games < Hearthpulse.Core.Stats.DeckDetails.SmallSample;

    /// <summary>
    /// The win rate's colour, the one rule of every win rate in the app (<see cref="Hearthpulse.Core.Constructed.MetaTiers.WinRateSign"/>):
    /// green from 53 %, red up to 47 %, plain text between; 0 with too few games, where the rate is dimmed (<see cref="Few"/>).
    /// </summary>
    public int WinSign => Games == 0 || Few ? 0 : Hearthpulse.Core.Constructed.MetaTiers.WinRateSign(WinFraction);

    /// <summary>The win rate's tip: what it is, and with too few games that it says little yet.</summary>
    public string WinTip => Few ? Hearthpulse.Core.Stats.DeckVersionsText.FewGamesTip : Loc.T("Main.Table.WinRate");

    /// <summary>The win rate's colour key (<see cref="DisplayRules.WinKey"/>): Win, Loss, Even, or Few (dimmed).</summary>
    public string WinKey => Few ? "Few" : WinSign switch { > 0 => "Win", < 0 => "Loss", _ => "Even" };

    public bool HasHero => HeroCardId.Length > 0;

    /// <summary>"Warrior · 10 Nov" under the name; the date alone when the name already says the class.</summary>
    public string Caption => Class.Length == 0 || RowText.NameHasClass(Name, Class) ? LastPlayed : $"{Class} · {LastPlayed}";

    public string AccessibleName => RowText.Join(Name, Versions, Caption, Record, WinRate);
}

/// <summary>
/// The deck a Standard or Wild banner names (Graphite headers): the one played most in the format, whose class hero is
/// the banner's art. <see cref="Archetype"/> is empty when the format's meta cannot place it (or is not loaded).
/// </summary>
public sealed record CtSpotlightDeck(string Key, string Name, string Class, string Archetype, int Games, string Record, string WinRate, string WinKey, string WinTip)
    : IImmutableView
{
    public bool HasArchetype => Archetype.Length > 0;

    /// <summary>"Warrior · 24 games · 14–10" beside the win rate.</summary>
    public string Caption => string.Join(" · ", new[] { Class, Loc.P("Main.Ct.SpotlightGames", Games), Record }.Where(s => s.Length > 0));
}

public sealed record StatTile(string Label, string Value, string Detail, int Sign = 0, int DetailSign = 0, bool Missing = false) : IImmutableView;
