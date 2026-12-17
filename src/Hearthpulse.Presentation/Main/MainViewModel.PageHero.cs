#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Overlay;
#endif
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The hero behind each main-window page (V3 direction A, <c>docs/design-identity.md</c>), picked from finished games
/// only: its art comes from the HearthstoneJSON cache, the installer carries none.
/// </summary>
public static class PageHeroes
{
    /// <summary>Calm neutral art for Settings and for a page with nothing played yet: Harth Stonebrew, the innkeeper.</summary>
    public const string Innkeeper = "GIFT_01";

    /// <summary>Bob, the Battlegrounds page's art before a game there.</summary>
    public const string Bob = "TB_BaconShopBob";

    /// <summary>Games a Battlegrounds hero needs before its average place makes it the best one.</summary>
    public const int BestHeroGames = 3;

    /// <summary>
    /// The art for <paramref name="page"/> (a <see cref="MainViewModel.NavPages"/> name): home the last game's hero,
    /// Battlegrounds the best hero, Standard and Wild the class of the deck played most there, Arena and Brawl the last
    /// game's hero in the mode, History the open game's hero, Settings the innkeeper. A page with nothing played falls
    /// back to the last game's hero, then to the innkeeper (Bob on Battlegrounds).
    /// </summary>
    /// <param name="lastHero">The hero of the last game, of any mode.</param>
    /// <param name="games">Finished games, newest first.</param>
    public static string For(string page, string? lastHero, IReadOnlyList<GameRecord> games, IEnumerable<DeckFamily> families,
                             string? openMatchHero, Func<string, string> classHero)
    {
        var last = Hero(lastHero);
        var hero = page switch
        {
            "Overview" => last,
            "Battlegrounds" => BestBattlegroundsHero(games) ?? Bob,
            ConstructedPage.Standard or ConstructedPage.Wild => SpotlightDeck(families, ConstructedPage.FormatOf(page)) is { } deck ? classHero(deck.PlayerClass) : null,
            "Arena" => games.FirstOrDefault(StatsFilter.IsArena) is { PlayerClass.Length: > 0 } run ? classHero(run.PlayerClass) : null,
            "Brawl" => Hero(games.FirstOrDefault(g => g.Mode == "Brawl")?.HeroCardId),
            "History" => Hero(openMatchHero),
            "Settings" => Innkeeper,
            _ => null,
        };
        return Hero(hero) ?? last ?? Innkeeper;
    }

    /// <summary>The Battlegrounds hero with the best average place over <see cref="BestHeroGames"/> games or more, else the one played most.</summary>
    private static string? BestBattlegroundsHero(IReadOnlyList<GameRecord> games)
    {
        var heroes = games.Where(g => g.Mode is "Battlegrounds" or "Duos" && g.Placement > 0 && g.HeroCardId.Length > 0)
            .GroupBy(g => g.HeroCardId, StringComparer.Ordinal)
            .ToList();
        return (heroes.Where(h => h.Count() >= BestHeroGames).MinBy(h => h.Average(g => g.Placement))
                ?? heroes.MaxBy(h => h.Count()))?.Key;
    }

    /// <summary>
    /// The deck a Standard or Wild page puts in its banner: the one played most in the format, with a class. Its class's
    /// hero is the banner's art, so the name and the art always agree.
    /// </summary>
    public static DeckFamily? SpotlightDeck(IEnumerable<DeckFamily> families, string formatType) =>
        ConstructedPage.Decks(families, formatType).Where(f => f.Record.Games > 0 && f.PlayerClass.Length > 0).MaxBy(f => f.Record.Games);

    private static string? Hero(string? cardId) => string.IsNullOrEmpty(cardId) ? null : cardId;
}

public sealed partial class MainViewModel
{
    private string _shownPage = NavPages[0];
    private string? _openMatchHero;

    /// <summary>
    /// The art behind the page on screen, or null while the page background is off: the hero the player chose for every
    /// page, else Settings shows the theme's hero and the other pages pick by page and mode.
    /// </summary>
    public string? PageHero => !Settings.PageHeroes ? null
        : Settings.BackgroundHero.Length > 0 ? Settings.BackgroundHero
        : _shownPage == "Settings" ? CurrentTheme.Hero
        : PageHeroes.For(_shownPage, Recent.FirstOrDefault(g => g.HeroCardId.Length > 0)?.HeroCardId, _allGames.Count > 0 ? _allGames : _historyGames,
            _deckFamilies, MatchOpen ? _openMatchHero : null, ClassHero);

    /// <summary>The games, decks, open match or page behind <see cref="PageHero"/> changed.</summary>
    private void RaisePageHero() => Raise(nameof(PageHero));

    private CtSpotlightDeck? _ctSpotlight;

    /// <summary>
    /// The deck the Standard or Wild banner names (<see cref="PageHeroes.SpotlightDeck"/>: the same deck whose class hero is
    /// the art), with its archetype when the format's meta places it; null with no deck played in the format.
    /// </summary>
    public CtSpotlightDeck? CtSpotlight { get => _ctSpotlight; private set => Set(ref _ctSpotlight, value); }

    /// <summary>Picks <see cref="CtSpotlight"/> again from the deck families of the format on screen.</summary>
    private void RefreshCtSpotlight()
    {
        if (PageHeroes.SpotlightDeck(_deckFamilies, _ctFormat) is not { } deck)
        {
            CtSpotlight = null;
            return;
        }

        var record = deck.Record;
        var few = record.Games < DeckDetails.SmallSample;
        var archetype = ConstructedStats.ArchetypeOf(deck.Main.DeckCode, deck.PlayerClass, ConstructedMetaFor(_ctFormat), _cards)?.Name ?? string.Empty;
        CtSpotlight = new CtSpotlightDeck(
            deck.Key,
            deck.Name,
            OverlayViewModel.ClassName(deck.PlayerClass),
            archetype,
            record.Games,
            $"{record.Wins}–{record.Losses}",
            (record.WinRate ?? 0).ToString("P0", System.Globalization.CultureInfo.CurrentCulture),
            DisplayRules.WinKey(record.WinRate, few),
            few ? DeckVersionsText.FewGamesTip : Loc.T("Main.Table.WinRate"));
    }
}
