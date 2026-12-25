using System.Globalization;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Api;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Overlay;
#endif

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>One copyable Brawl deck row shown on the Brawl page.</summary>
public sealed class BrawlDeckRow : Observable
{
    public const string CopyGlyph = "\U000F018F";
    public const string CopiedGlyph = "\U000F012C";

    private bool _copied;

    public BrawlDeckRow(string title, string subtitle, string heroCardId, string code)
    {
        Title = title;
        Subtitle = subtitle;
        HeroCardId = heroCardId;
        Code = code;
    }

    public string Title { get; }

    public string Subtitle { get; }

    public bool HasSubtitle => Subtitle.Length > 0;

    public string HeroCardId { get; }

    public bool HasHero => HeroCardId.Length > 0;

    public string Code { get; }

    /// <summary>The six cards the deck is known by, like a deck on Home; empty before the cards are loaded.</summary>
    public IReadOnlyList<StripCard> Cards { get; init; } = [];

    public bool HasCards => Cards.Count > 0;

    public string CardsTitle => Loc.F("Main.Home.Deck.Spoken", Title);

    public bool Copied
    {
        get => _copied;
        internal set
        {
            if (Set(ref _copied, value))
            {
                Raise(nameof(ButtonGlyph));
                Raise(nameof(ButtonText));
                Raise(nameof(CopyAutomationName));
            }
        }
    }

    public string ButtonGlyph => _copied ? CopiedGlyph : CopyGlyph;

    public string ButtonText => Loc.T(_copied ? "Brawl.Decks.Copied" : "Brawl.Decks.Copy");

    public string CopyAutomationName => Loc.F(_copied ? "Brawl.Decks.CopiedA11y" : "Brawl.Decks.CopyA11y", Title);

    internal void RefreshLanguage()
    {
        Raise(nameof(ButtonText));
        Raise(nameof(CopyAutomationName));
    }
}

/// <summary>
/// The Brawl page's week overview, hs-manacost.ru article card, and copyable Brawl deck rows (docs/brawl.md).
/// </summary>
public sealed partial class MainViewModel
{
    internal const int MaxShownCommunityBrawlDecks = 5;
    internal const int MaxShownArticleBrawlDecks = 8;

    private BrawlArticles _brawlArticles = BrawlArticles.Empty;
    private IReadOnlyList<BrawlDeckStat> _brawlApiDecks = [];
    private IReadOnlyList<BrawlDeckRow> _brawlDeckRows = [];
    private string? _copiedBrawlDeckCode;
    private RelayCommand? _openBrawlArticle;
    private RelayCommand? _openBrawlDecks;

    /// <summary>Clock (UTC) for the Brawl end countdown; tests may pin it.</summary>
    internal Func<DateTime> BrawlClock { get; set; } = () => DateTime.UtcNow;

    /// <summary>The articles the host loaded (start-up and every refresh); nothing current takes the article off the stage.</summary>
    public void SetBrawlArticles(BrawlArticles articles)
    {
        ArgumentNullException.ThrowIfNull(articles);
        _brawlArticles = articles;
        RebuildBrawlDecks();
        RaiseBrawlArticle();
    }

    /// <summary>Community Brawl decklists loaded from Hearthpulse data; used when the article has no embedded deck codes.</summary>
    public void SetBrawlDecks(IReadOnlyList<BrawlDeckStat> decks)
    {
        ArgumentNullException.ThrowIfNull(decks);
        _brawlApiDecks = decks;
        RebuildBrawlDecks();
        RaiseBrawlArticle();
    }

    /// <summary>Marks <paramref name="chosen"/> as copied in the deck list so its button confirms the action.</summary>
    public void MarkBrawlDeckCopied(BrawlDeckRow chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        _copiedBrawlDeckCode = chosen.Code;
        foreach (var row in _brawlDeckRows)
        {
            row.Copied = string.Equals(row.Code, chosen.Code, StringComparison.Ordinal);
        }
    }

    public bool BrawlHasNamedTitle => Loc.IsRussian && _brawlArticles.Main is { BrawlName.Length: > 0 };

    public string BrawlWeekTitle =>
        BrawlHasNamedTitle && _brawlArticles.Main is { } main ? main.BrawlName : Loc.T("Brawl.Week.Title");

    public string BrawlEndsText
    {
        get
        {
            var now = BrawlClock();
            DateTime? endsUtc = _brawlArticles.Main is { } main ? main.EndsAtUtc
                : _brawlShownMeta is { HasData: true } meta && (meta.FetchedAt is null || now - meta.FetchedAt.Value <= BrawlStaleAfter)
                    ? ManacostArticles.NextWednesdayChangeoverUtc(now, twoWeeks: false)
                    : null;
            if (endsUtc is not { } end || end <= now)
            {
                return string.Empty;
            }

            var remaining = end - now;
            var local = end.ToLocalTime();
            if (remaining.TotalHours < 24)
            {
                return Loc.F("Brawl.Week.EndsToday", local);
            }

            var days = Math.Max(1, (int)Math.Ceiling(remaining.TotalDays));
            return Loc.P("Brawl.Week.EndsDays", days, local);
        }
    }

    public bool BrawlHasEnds => BrawlEndsText.Length > 0;

    public string BrawlRulesSummary => Loc.IsRussian && _brawlArticles.Main is { RulesSummary.Length: > 0 } main ? main.RulesSummary : string.Empty;

    public bool BrawlHasRules => BrawlRulesSummary.Length > 0;

    public IReadOnlyList<string> BrawlRuleBullets => Loc.IsRussian && _brawlArticles.Main is { RulePoints.Count: > 0 } main ? main.RulePoints : [];

    public bool BrawlHasRuleBullets => BrawlRuleBullets.Count > 0;

    public bool BrawlArticleShown => _brawlArticles.Main is not null;

    public string BrawlArticleTitle => _brawlArticles.Main?.Title ?? string.Empty;

    public string BrawlArticleMeta => _brawlArticles.Main is { } a ? Loc.F("Brawl.Article.Meta", a.Date.ToLocalTime(), ManacostArticles.Host) : string.Empty;

    public string BrawlArticleExcerpt => _brawlArticles.Main?.Excerpt ?? string.Empty;

    public bool BrawlArticleHasExcerpt => BrawlArticleExcerpt.Length > 0;

    /// <summary>Shows the teaser on the article card only when the rules aren't on the stage already.</summary>
    public bool BrawlArticleShowExcerpt => BrawlArticleHasExcerpt && !BrawlHasRules;

    public string? BrawlArticleCover => _brawlArticles.Main?.CoverFile;

    public bool BrawlArticleHasCover => BrawlArticleCover is not null;

    public bool BrawlArticleInRussianNote => !Loc.IsRussian;

    public bool BrawlDecksShown => _brawlArticles.Decks is not null;

    public string BrawlDecksTitle => _brawlArticles.Decks is { } d ? Loc.F("Brawl.Article.Decks", d.Title) : string.Empty;

    public IReadOnlyList<BrawlDeckRow> BrawlDeckRows { get => _brawlDeckRows; private set => Set(ref _brawlDeckRows, value); }

    public bool BrawlHasDeckRows => _brawlDeckRows.Count > 0;

    public bool BrawlDecksEmpty => _brawlDeckRows.Count == 0;

    public string BrawlDecksEmptyText =>
        _brawlArticles.Main is { NoDeckNeeded: true } ? Loc.T("Brawl.Decks.PresetEmpty") : Loc.T("Brawl.Decks.Empty");

    public bool BrawlDecksCardShown => BrawlArticleShown || BrawlHasDeckRows;

    public RelayCommand OpenBrawlArticle => _openBrawlArticle ??= new RelayCommand(() => OpenOnSite(_brawlArticles.Main?.Link));

    public RelayCommand OpenBrawlDecks => _openBrawlDecks ??= new RelayCommand(() => OpenOnSite(_brawlArticles.Decks?.Link));

    /// <summary>Opens a link only when it is on hs-manacost.ru over https (the list is checked when read too).</summary>
    internal static bool OpenOnSite(Uri? link) => ManacostArticles.OnSite(link?.AbsoluteUri) is { } safe && SystemBrowser.Open(safe);

    private void RebuildBrawlDecks()
    {
        var rows = new List<BrawlDeckRow>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var articleDecks = (_brawlArticles.Main?.Decks ?? []).Concat(_brawlArticles.Decks?.Decks ?? []);
        foreach (var deck in articleDecks)
        {
            if (!seen.Add(deck.Code))
            {
                continue;
            }

            var classLabel = deck.Class is { Length: > 0 } c ? OverlayViewModel.ClassName(c) : string.Empty;
            var title = deck.Title.Length > 0 ? deck.Title : classLabel.Length > 0 ? classLabel : Loc.T("Brawl.Decks.DefaultName");
            var hero = deck.Class is { Length: > 0 } cls ? ClassHero(cls) : string.Empty;
            var parts = new List<string>(3);
            if (classLabel.Length > 0 && !string.Equals(title, classLabel, StringComparison.OrdinalIgnoreCase))
            {
                parts.Add(classLabel);
            }

            if (deck.CardCount > 0)
            {
                parts.Add(Loc.P("Brawl.Decks.Cards", deck.CardCount));
            }

            rows.Add(new BrawlDeckRow(title, Capital(string.Join(", ", parts)), hero, deck.Code)
            {
                Cards = KnownCards(deck.Code),
                Copied = string.Equals(deck.Code, _copiedBrawlDeckCode, StringComparison.Ordinal),
            });
            if (rows.Count >= MaxShownArticleBrawlDecks)
            {
                break;
            }
        }

        if (rows.Count == 0 && _brawlApiDecks.Count > 0)
        {
            var picked = PickTopCommunityDecks(_brawlApiDecks, MaxShownCommunityBrawlDecks);
            var culture = CultureInfo.CurrentCulture;
            foreach (var deck in picked)
            {
                var classLabel = deck.Class.Length > 0 ? OverlayViewModel.ClassName(deck.Class) : string.Empty;
                var rawName = deck.Title.Length > 0
                    ? (Loc.IsRussian ? ArchetypeNames.RussianLabel(deck.Title) : deck.Title)
                    : classLabel;
                var title = rawName.Length > 0 ? rawName : Loc.T("Brawl.Decks.DefaultName");
                var hero = deck.Class.Length > 0 ? ClassHero(deck.Class) : string.Empty;
                var parts = new List<string>(3);
                if (classLabel.Length > 0 && !title.Contains(classLabel, StringComparison.OrdinalIgnoreCase))
                {
                    parts.Add(classLabel);
                }

                if (deck.WinRate is { } rate)
                {
                    parts.Add(Loc.F("Brawl.Decks.WinRate", rate.ToString("P1", culture)));
                }

                if (deck.Games > 0)
                {
                    parts.Add(Loc.P("Stats.Games", deck.Games));
                }

                rows.Add(new BrawlDeckRow(title, Capital(string.Join(", ", parts)), hero, deck.Code)
                {
                    Cards = KnownCards(deck.Code),
                    Copied = string.Equals(deck.Code, _copiedBrawlDeckCode, StringComparison.Ordinal),
                });
            }
        }

        BrawlDeckRows = rows;
    }

    private IReadOnlyList<StripCard> KnownCards(string code) =>
        DeckString.TryDecode(code) is { } deck ? HomeTable.KnownBy(deck.Cards.Keys.Select(_cards.Get).OfType<Card>()) : [];

    private static List<BrawlDeckStat> PickTopCommunityDecks(IReadOnlyList<BrawlDeckStat> decks, int limit)
    {
        var chosen = new List<BrawlDeckStat>(limit);
        var seenCodes = new HashSet<string>(StringComparer.Ordinal);
        var seenClasses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var deck in decks.OrderByDescending(d => d.Games >= 20 ? 1 : 0).ThenByDescending(d => d.WinRate ?? 0).ThenByDescending(d => d.Games))
        {
            if (deck.Class.Length > 0 && seenClasses.Add(deck.Class) && seenCodes.Add(deck.Code))
            {
                chosen.Add(deck);
                if (chosen.Count >= limit)
                {
                    return chosen;
                }
            }
        }

        foreach (var deck in decks)
        {
            if (seenCodes.Add(deck.Code))
            {
                chosen.Add(deck);
                if (chosen.Count >= limit)
                {
                    break;
                }
            }
        }

        return chosen;
    }

    private void RaiseBrawlArticle()
    {
        Raise(nameof(BrawlHasNamedTitle));
        Raise(nameof(BrawlWeekTitle));
        Raise(nameof(BrawlEndsText));
        Raise(nameof(BrawlHasEnds));
        Raise(nameof(BrawlRulesSummary));
        Raise(nameof(BrawlHasRules));
        Raise(nameof(BrawlRuleBullets));
        Raise(nameof(BrawlHasRuleBullets));
        Raise(nameof(BrawlArticleShown));
        Raise(nameof(BrawlArticleTitle));
        Raise(nameof(BrawlArticleMeta));
        Raise(nameof(BrawlArticleExcerpt));
        Raise(nameof(BrawlArticleHasExcerpt));
        Raise(nameof(BrawlArticleShowExcerpt));
        Raise(nameof(BrawlArticleCover));
        Raise(nameof(BrawlArticleHasCover));
        Raise(nameof(BrawlArticleInRussianNote));
        Raise(nameof(BrawlDecksShown));
        Raise(nameof(BrawlDecksTitle));
        Raise(nameof(BrawlHasDeckRows));
        Raise(nameof(BrawlDecksEmpty));
        Raise(nameof(BrawlDecksEmptyText));
        Raise(nameof(BrawlDecksCardShown));
        foreach (var row in _brawlDeckRows)
        {
            row.RefreshLanguage();
        }
    }
}
