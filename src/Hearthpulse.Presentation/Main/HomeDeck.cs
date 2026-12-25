using System.Globalization;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
using Hearthpulse.Core;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Main.Home;
#else
using Hearthpulse.UI.Main.Home;
#endif

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>A bar of a deck banner's mana curve: its height in pixels (of <see cref="HomeDeck.CurveHeight"/>) and what it counts.</summary>
public sealed record HomeDeckBar(double Height, string Tip) : IImmutableView;

/// <summary>
/// A deck banner on the home page: its key card's art in a square at its own proportions (the deck's priciest
/// legendary, else its priciest card, never the one an earlier banner shows), the class hero as a small round icon, the
/// deck's name, "56 % · 41 games" and its mana curve.
/// </summary>
public sealed record HomeDeck(string Key, string Name, string HeroCardId, string ArtCardId, string Line, IReadOnlyList<HomeDeckBar> Curve,
    string WinRate = "", string Games = "", int WinSign = 0, bool Few = false) : IImmutableView
{
    /// <summary>The row of cards the deck is known by: its legendaries, then its priciest cards, by cost.</summary>
    public IReadOnlyList<StripCard> Cards { get; init; } = [];

    /// <summary>"5–5, 4 декабря": the wins, the losses and the day of the last game.</summary>
    public string Record { get; init; } = string.Empty;

    /// <summary>The whole row in words, for a screen reader.</summary>
    public string Spoken => $"{Name}, {Record}, {WinRate}";

    public string CardsTitle => Loc.F("Main.Home.Deck.Spoken", Name);

    /// <summary>The win rate's colour key (DisplayRules.WinKey): Win, Loss, Even, or Few (dimmed).</summary>
    public string WinKey => Few ? "Few" : WinSign switch { > 0 => "Win", < 0 => "Loss", _ => "Even" };

    /// <summary>" · few games" after the games when there are too few to judge the win rate, else empty.</summary>
    public string FewNote => Few ? " · " + Loc.T("Deck.Versions.FewGames") : "";

    /// <summary>The tallest bar of the curve, in pixels.</summary>
    public const double CurveHeight = 24;

    /// <summary>Costs 0 to 6 and "7+".</summary>
    private const int CurveCosts = 8;

    /// <summary>
    /// The narrowest a banner may be: the key card's art (102) and beside it the name, the line and the mana curve
    /// (bug-hunt #29: three in a row at the narrowest window left the name three letters long).
    /// </summary>
    public const double BannerMinWidth = 260;

    /// <summary>The gap right of each banner; the list reaches that far past the card's right edge, so the last banner ends on it.</summary>
    public const double BannerGap = 12;

    /// <summary>How many banners a list <paramref name="width"/> wide (gaps included) shows in a row: each keeps <see cref="BannerMinWidth"/>, three at most.</summary>
    public static int ColumnsFor(double width) => Math.Clamp((int)(width / (BannerMinWidth + BannerGap)), 1, 3);

    /// <summary>The <paramref name="count"/> decks played last of <paramref name="families"/>, with games recorded.</summary>
    /// <param name="families">The decks to choose from.</param>
    /// <param name="classHero">A class's default hero.</param>
    /// <param name="cards">The card data.</param>
    /// <param name="count">How many of them.</param>
    /// <param name="versions">The record names how many versions a merged deck has.</param>
    public static IReadOnlyList<HomeDeck> Latest(IEnumerable<DeckFamily> families, Func<string, string> classHero, CardDb cards, int count = 3, bool versions = false)
    {
        var shown = new HashSet<string>(StringComparer.Ordinal);
        return families.Where(f => f.Record.Games > 0)
            .OrderByDescending(f => f.LastPlayed)
            .Take(count)
            .Select(f =>
            {
                var deck = f.Main.Cards.Select(c => (Card: cards.Get(c.Key), Copies: c.Value)).Where(c => c.Card is not null).ToList();
                var art = deck.Select(c => c.Card!)
                    .OrderByDescending(c => c.IsLegendary).ThenByDescending(c => c.Cost).ThenBy(c => c.Name, StringComparer.Ordinal)
                    .FirstOrDefault(c => shown.Add(c.Id))?.Id ?? classHero(f.PlayerClass);
                // Graphite: the win rate in its result colour (the app's one rule, MetaTiers.WinRateSign), dimmed with too
                // few games to tell; the games muted beside it
                var rate = f.Record.WinRate ?? 0;
                var few = f.Record.Games < DeckDetails.SmallSample;
                var winRate = rate.ToString("P0", CultureInfo.CurrentCulture);
                var games = Loc.P("Stats.Games", f.Record.Games);
                return new HomeDeck(
                    f.Key,
                    f.Name,
                    classHero(f.PlayerClass),
                    art,
                    few ? winRate + " · " + games + "\n" + DeckVersionsText.FewGamesTip : winRate + " · " + games,
                    CurveOf(deck.Select(c => (c.Card!.Cost, c.Copies))),
                    winRate,
                    " · " + games,
                    few ? 0 : Hearthpulse.Core.Constructed.MetaTiers.WinRateSign(rate),
                    few)
                {
                    Cards = deck.Select(c => c.Card!)
                        .OrderByDescending(c => c.IsLegendary).ThenByDescending(c => c.Cost).ThenBy(c => c.Name, StringComparer.Ordinal)
                        .Take(HomeTable.CardsShown)
                        .OrderBy(c => c.Cost).ThenBy(c => c.Name, StringComparer.Ordinal)
                        .Select(HomeTable.CardOf).ToList(),
                    Record = $"{f.Record.Wins}–{f.Record.Losses}, {f.LastPlayed.ToString("d MMMM", Loc.DateCulture)}"
                        + (versions && f.IsMerged ? $", {Loc.P("Deck.VersionCount", f.Versions.Count)}" : string.Empty),
                };
            })
            .ToList();
    }

    /// <summary>
    /// The deck played most on the stage of Standard and Wild: its win rate where a game has its place, its record, its
    /// archetype when the format's meta places it, and the cards it is known by.
    /// </summary>
    internal static HomeStage StageOf(DeckFamily family, HomeDeck deck, string archetype) => new(
        deck.Key,
        deck.WinRate,
        IsPlace: true,
        deck.WinKey,
        deck.HeroCardId,
        deck.Name,
        Loc.T("Stats.Ct.TopDeck"),
        string.Join(", ", new[] { Loc.P("Stats.Games", family.Record.Games), $"{family.Record.Wins}–{family.Record.Losses}", archetype }.Where(s => s.Length > 0)),
        string.Empty,
        0,
        new HomeTable([], deck.Cards, string.Empty, deck.Cards.Count > 0 ? string.Empty : Loc.T("Stats.Ct.NoCardList")),
        Replay: null)
    {
        IsDeck = true,
    };

    /// <summary>Cards per cost, 0 to 7+, as bar heights: the fullest cost is <see cref="CurveHeight"/>, an empty one a 2 px stub.</summary>
    internal static IReadOnlyList<HomeDeckBar> CurveOf(IEnumerable<(int Cost, int Copies)> cards)
    {
        var counts = new int[CurveCosts];
        foreach (var (cost, copies) in cards)
        {
            counts[Math.Clamp(cost, 0, CurveCosts - 1)] += copies;
        }

        var most = Math.Max(1, counts.Max());
        return counts.Select((n, cost) => new HomeDeckBar(
                n == 0 ? 2 : Math.Max(4, Math.Round(CurveHeight * n / most)),
                Loc.F("Main.Home.CurveTip", cost == CurveCosts - 1 ? "7+" : cost.ToString(CultureInfo.CurrentCulture), n)))
            .ToList();
    }
}
