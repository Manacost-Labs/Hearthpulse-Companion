#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Collection;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The Collection page's card browser (docs/collection-page.md, "Cards"): every collectible card with the copies owned,
/// picked by ownership, the page's format, class, set, cost, rarity and name words (the card data's names and, once
/// loaded, the other of the Russian and English ones), with the sum of the selection. The cards are counted with the
/// sets on a pool thread; a filter only picks among them, on the UI thread (a few milliseconds for every card there is).
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The languages a card is found by: the card data's own and these.</summary>
    private static readonly string[] CardNameLocales = ["enUS", "ruRU"];

    private CardOwnership _cardOwnership;
    private string _cardClass = string.Empty;
    private string _cardSet = string.Empty;
    private int? _cardCost;
    private string _cardRarity = string.Empty;
    private string _cardSearch = string.Empty;
    private IReadOnlyList<CollectionCardView> _cardItems = [];
    private IReadOnlyList<CollectionSumTile> _cardSum = [];
    private double _cardSumFraction;
    private string _cardCount = string.Empty;
    private string _cardsNone = string.Empty;
    private IReadOnlyList<CollectionCardChoice> _cardClasses = [];
    private IReadOnlyList<CollectionCardChoice> _cardSets = [];
    private IReadOnlyList<CollectionCardChoice> _cardRarities = [];
    private IReadOnlyList<MetaChoice> _cardCosts = [];

    // The views of the cards shown so far, for one count of the cards, language and saved-data dim.
    private readonly Dictionary<string, CollectionCardView> _cardViews = new(StringComparer.Ordinal);
    private (IReadOnlyList<CollectionCard>? Of, string Language, double Dim) _cardViewsOf;

    // The other languages' names by locale, and the locales asked for (once each).
    private readonly Dictionary<string, IReadOnlyDictionary<string, string>> _cardNames = new(StringComparer.Ordinal);
    private readonly HashSet<string> _cardNamesAsked = new(StringComparer.Ordinal);

    private RelayCommand? _setCollectionCardCost;
    private RelayCommand? _resetCollectionCards;
    private RelayCommand? _clearCollectionCardSearch;

    /// <summary>
    /// Loads the names of a locale's collectible cards by card id (<c>CardNames.LoadAsync</c>), set by the host. Without
    /// it the search finds the cards by the card data's names only.
    /// </summary>
    public Func<string, CancellationToken, Task<IReadOnlyDictionary<string, string>>>? LoadCardNames { get; set; }

    public bool CollectionTabCards { get => _collectionTab == "Cards"; set => PickCollectionTab("Cards", value); }

    public bool CollectionCardsShown => _collectionTab == "Cards" && !HasCollectionPageEmpty;

    public bool CollectionCardsAll { get => _cardOwnership == CardOwnership.All; set => PickCardOwnership(CardOwnership.All, value); }

    public bool CollectionCardsOwned { get => _cardOwnership == CardOwnership.Owned; set => PickCardOwnership(CardOwnership.Owned, value); }

    public bool CollectionCardsMissing { get => _cardOwnership == CardOwnership.Missing; set => PickCardOwnership(CardOwnership.Missing, value); }

    /// <summary>Every class in the game's order and the neutral cards, after "All classes".</summary>
    public IReadOnlyList<CollectionCardChoice> CollectionCardClasses { get => _cardClasses; private set => Set(ref _cardClasses, value); }

    /// <summary>The picked class's place in <see cref="CollectionCardClasses"/>; a list replaced under the box (-1) keeps the pick.</summary>
    public int CollectionCardClassIndex { get => IndexOfChoice(_cardClasses, _cardClass); set => PickCardChoice(_cardClasses, value, ref _cardClass); }

    /// <summary>The format's sets, newest first, after "All expansions".</summary>
    public IReadOnlyList<CollectionCardChoice> CollectionCardSets { get => _cardSets; private set => Set(ref _cardSets, value); }

    public int CollectionCardSetIndex { get => IndexOfChoice(_cardSets, _cardSet); set => PickCardChoice(_cardSets, value, ref _cardSet); }

    public IReadOnlyList<CollectionCardChoice> CollectionCardRarities { get => _cardRarities; private set => Set(ref _cardRarities, value); }

    public int CollectionCardRarityIndex { get => IndexOfChoice(_cardRarities, _cardRarity); set => PickCardChoice(_cardRarities, value, ref _cardRarity); }

    /// <summary>The mana costs as chips: All, 0 to 6, 7+.</summary>
    public IReadOnlyList<MetaChoice> CollectionCardCosts { get => _cardCosts; private set => Set(ref _cardCosts, value); }

    /// <summary>Picks a mana cost chip by its key ("" for every cost, "7" for 7 or more).</summary>
    public RelayCommand SetCollectionCardCost => _setCollectionCardCost ??= new RelayCommand(p =>
    {
        if (p is not string key)
        {
            return;
        }

        int? cost = int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? Math.Min(value, CollectionCards.CostOrMore) : null;
        if (cost != _cardCost)
        {
            _cardCost = cost;
            CollectionCardCosts = CostChoices();
            ApplyCollectionCards();
        }
    });

    /// <summary>Words of a card's name: the cards are picked again with every change.</summary>
    public string CollectionCardSearch
    {
        get => _cardSearch;
        set
        {
            if (Set(ref _cardSearch, value ?? string.Empty))
            {
                Raise(nameof(HasCollectionCardSearch));
                ApplyCollectionCards();
            }
        }
    }

    public bool HasCollectionCardSearch => _cardSearch.Length > 0;

    public RelayCommand ClearCollectionCardSearch => _clearCollectionCardSearch ??= new RelayCommand(() => CollectionCardSearch = string.Empty);

    /// <summary>A filter of the browser's own is set (the format is the page's): "Reset filters" is offered.</summary>
    public bool CollectionCardsFiltered =>
        _cardOwnership != CardOwnership.All || _cardClass.Length > 0 || _cardSet.Length > 0 || _cardCost is not null || _cardRarity.Length > 0
        || _cardSearch.Length > 0;

    /// <summary>Every filter of the browser back to all cards (the page's format stays).</summary>
    public RelayCommand ResetCollectionCards => _resetCollectionCards ??= new RelayCommand(() =>
    {
        _cardOwnership = CardOwnership.All;
        _cardClass = _cardSet = _cardRarity = string.Empty;
        _cardCost = null;
        _cardSearch = string.Empty;
        Raise(nameof(CollectionCardSearch));
        Raise(nameof(HasCollectionCardSearch));
        CollectionCardCosts = CostChoices();
        RaiseCardPicks();
        ApplyCollectionCards();
    });

    /// <summary>The cards the filters let through, in the game's order: by class, cost and name.</summary>
    public IReadOnlyList<CollectionCardView> CollectionCardItems { get => _cardItems; private set => Set(ref _cardItems, value); }

    /// <summary>The selection's sum (the ownership filter aside): cards owned, dust for the missing copies.</summary>
    public IReadOnlyList<CollectionSumTile> CollectionCardSum { get => _cardSum; private set => Set(ref _cardSum, value); }

    /// <summary>The selection's cards owned, 0..1: the bar under the sum.</summary>
    public double CollectionCardSumFraction { get => _cardSumFraction; private set => Set(ref _cardSumFraction, value); }

    /// <summary>How many cards are shown: "1 234 cards".</summary>
    public string CollectionCardCount { get => _cardCount; private set => Set(ref _cardCount, value); }

    /// <summary>The filters let no card through: what to do about it. Empty while cards are shown.</summary>
    public string CollectionCardsNone { get => _cardsNone; private set => Set(ref _cardsNone, value); }

    public bool HasCollectionCardsNone => _cardsNone.Length > 0;

    private void PickCardOwnership(CardOwnership ownership, bool on)
    {
        if (on && ownership != _cardOwnership)
        {
            _cardOwnership = ownership;
            RaiseCardPicks();
            ApplyCollectionCards();
        }
    }

    private void PickCardChoice(IReadOnlyList<CollectionCardChoice> choices, int index, ref string key)
    {
        if (index < 0 || index >= choices.Count || choices[index].Key == key)
        {
            return;
        }

        key = choices[index].Key;
        RaiseCardPicks();
        ApplyCollectionCards();
    }

    private static int IndexOfChoice(IReadOnlyList<CollectionCardChoice> choices, string key)
    {
        for (var i = 0; i < choices.Count; i++)
        {
            if (choices[i].Key == key)
            {
                return i;
            }
        }

        return choices.Count > 0 ? 0 : -1;
    }

    private void RaiseCardPicks()
    {
        Raise(nameof(CollectionCardsAll));
        Raise(nameof(CollectionCardsOwned));
        Raise(nameof(CollectionCardsMissing));
        Raise(nameof(CollectionCardClassIndex));
        Raise(nameof(CollectionCardSetIndex));
        Raise(nameof(CollectionCardRarityIndex));
        Raise(nameof(CollectionCardsFiltered));
    }

    /// <summary>The browser's lists in the current language and format, then the cards they pick.</summary>
    private void ShowCollectionCards()
    {
        CollectionArtOpacity = SavedDim(CollectionSaved);
        AskCardNames();
        if (_collectionPageData is not { } data || _collection is null)
        {
            ClearCollectionCards();
            return;
        }

        var format = CardFormat();
        IReadOnlyList<CollectionCardChoice> classes =
        [
            new(string.Empty, Loc.T("CollectionPage.Cards.Class.All"), string.Empty),
            .. CollectionClassOrder.Select(c => new CollectionCardChoice(c, ConstructedMeta.ClassName(c), string.Empty)),
            new("NEUTRAL", ConstructedMeta.ClassName("NEUTRAL"), string.Empty),
        ];
        IReadOnlyList<CollectionCardChoice> sets =
        [
            new(string.Empty, Loc.T("CollectionPage.Cards.Set.All"), string.Empty),
            .. data.Sets.Where(s => format switch
                {
                    CollectionFormat.Standard => s.Group == SetGroup.Standard,
                    CollectionFormat.Wild => s.Group != SetGroup.Classic,
                    _ => true,
                })
                .Select(s => new CollectionCardChoice(s.Set, CardSets.DisplayName(s.Set), s.Set)),
        ];
        IReadOnlyList<CollectionCardChoice> rarities =
        [
            new(string.Empty, Loc.T("CollectionPage.Cards.Rarity.All"), string.Empty),
            .. ShownRarities.Select(r => new CollectionCardChoice(r, RarityName(r), string.Empty)),
        ];

        // A set the format no longer shows is let go. A list is replaced only when it changed: a box handed a new list
        // loses its pick for a moment.
        if (!sets.Any(s => s.Key == _cardSet))
        {
            _cardSet = string.Empty;
        }

        if (!classes.SequenceEqual(_cardClasses))
        {
            CollectionCardClasses = classes;
        }

        if (!sets.SequenceEqual(_cardSets))
        {
            CollectionCardSets = sets;
        }

        if (!rarities.SequenceEqual(_cardRarities))
        {
            CollectionCardRarities = rarities;
        }

        var costs = CostChoices();
        if (!costs.SequenceEqual(_cardCosts))
        {
            CollectionCardCosts = costs;
        }

        RaiseCardPicks();
        ApplyCollectionCards();
    }

    private IReadOnlyList<MetaChoice> CostChoices() =>
    [
        new(string.Empty, Loc.T("CollectionPage.Cards.Cost.All"), _cardCost is null),
        .. Enumerable.Range(0, CollectionCards.CostOrMore + 1).Select(cost => new MetaChoice(
            cost.ToString(CultureInfo.InvariantCulture),
            cost < CollectionCards.CostOrMore ? cost.ToString(CultureInfo.CurrentCulture) : Loc.F("CollectionPage.Cards.Cost.More", cost),
            _cardCost == cost)),
    ];

    private CollectionFormat CardFormat() => _collectionFilter switch
    {
        "Standard" => CollectionFormat.Standard,
        "Wild" => CollectionFormat.Wild,
        _ => CollectionFormat.All,
    };

    /// <summary>Picks the cards the filters let through and sums the selection.</summary>
    private void ApplyCollectionCards()
    {
        if (_collectionTab != "Cards")
        {
            return;
        }

        if (_collectionPageData is not { } data || _collection is null)
        {
            ClearCollectionCards();
            return;
        }

        var cards = data.Cards;
        var query = new CollectionCardQuery
        {
            Format = CardFormat(),
            Class = _cardClass,
            Set = _cardSet,
            Cost = _cardCost,
            Rarity = _cardRarity,
            Search = _cardSearch,
        };
        var selection = cards.Find(query);
        var shown = _cardOwnership == CardOwnership.All ? selection : cards.Find(query with { Ownership = _cardOwnership });

        var dim = SavedDim(CollectionSaved);
        if (!ReferenceEquals(_cardViewsOf.Of, cards.All) || _cardViewsOf.Language != Loc.Instance.Language || _cardViewsOf.Dim != dim)
        {
            _cardViews.Clear();
            _cardViewsOf = (cards.All, Loc.Instance.Language, dim);
        }

        var items = shown.Select(c => CardView(c, dim)).ToList();
        // The same cards again (a status line, a pick that changed nothing): the grid keeps its tiles.
        if (!items.SequenceEqual(_cardItems, ReferenceEqualityComparer.Instance))
        {
            CollectionCardItems = items;
        }

        var sum = CollectionCards.Sum(selection);
        CollectionCardSum = sum.Cards == 0 ? [] :
        [
            new(Loc.T("CollectionPage.Cards.Sum.Owned"), Loc.F("CollectionPage.OfTotal", sum.CardsOwned, sum.Cards),
                sum.CardsOwned >= sum.Cards ? Loc.T("CollectionPage.Sum.Done") : Loc.P("CollectionPage.Cards.Sum.Missing", sum.Cards - sum.CardsOwned),
                Loc.T("CollectionPage.Cards.Sum.OwnedTip")),
            new(Loc.T("CollectionPage.Cards.Sum.Dust"),
                sum.DustToComplete == 0 && sum.UncraftableMissing == 0 ? Loc.T("CollectionPage.Sum.Done") : sum.DustToComplete.ToString("N0", CultureInfo.CurrentCulture),
                CardDustDetail(sum), Loc.T("CollectionPage.Cards.Sum.DustTip")),
        ];
        CollectionCardSumFraction = Fraction(sum.CardsOwned, sum.Cards);
        CollectionCardCount = Loc.P("CollectionPage.Cards.Count", items.Count);
        CollectionCardsNone = items.Count == 0 ? Loc.T("CollectionPage.Cards.None") : string.Empty;
        Raise(nameof(HasCollectionCardsNone));
        Raise(nameof(CollectionCardsFiltered));
    }

    private static string CardDustDetail(CollectionCardSum sum)
    {
        var marks = new List<string>(2);
        if (sum.DustEstimated && sum.DustToComplete > 0)
        {
            marks.Add(Loc.T("Collection.Mark.Estimate"));
        }

        if (sum.UncraftableMissing > 0)
        {
            marks.Add(Loc.P("CollectionPage.Set.Uncraftable", sum.UncraftableMissing));
        }

        return string.Join(" · ", marks);
    }

    private CollectionCardView CardView(CollectionCard card, double dim)
    {
        if (_cardViews.TryGetValue(card.Card.Id, out var view))
        {
            return view;
        }

        var name = card.Card.Name.Length > 0 ? card.Card.Name : card.Card.Id;
        var owned = card.IsOwned ? Loc.F("CollectionPage.Cards.Have", card.Have, card.Limit) : Loc.T("CollectionPage.Item.Out");
        var caption = card.Have >= card.Limit ? owned
            : owned + " · " + (card.DustEach is { } dust ? Loc.F("CollectionPage.Cards.Craft", dust) : Loc.T("CollectionPage.Cards.Uncraftable"));
        view = new CollectionCardView(card.Card.Id, name, card.IsOwned ? Loc.F("CollectionPage.Cards.Badge", card.Have) : string.Empty,
            caption, Loc.F("CollectionPage.Item.A11y", name, caption), (card.IsOwned ? 1 : NotOwnedOpacity) * dim);
        _cardViews[card.Card.Id] = view;
        return view;
    }

    private void ClearCollectionCards()
    {
        CollectionCardItems = [];
        CollectionCardSum = [];
        CollectionCardSumFraction = 0;
        CollectionCardCount = string.Empty;
        CollectionCardsNone = string.Empty;
        Raise(nameof(HasCollectionCardsNone));
    }

    /// <summary>The names of the other languages loaded so far (not the card data's own).</summary>
    private List<IReadOnlyDictionary<string, string>> OtherCardNames() =>
        [.. _cardNames.Where(p => p.Key != _cards.Locale).Select(p => p.Value)];

    /// <summary>Asks the host once for the names of each language the card data is not in.</summary>
    private void AskCardNames()
    {
        if (LoadCardNames is not { } load || _cards.Count == 0)
        {
            return;
        }

        foreach (var locale in CardNameLocales)
        {
            if (locale != _cards.Locale && _cardNamesAsked.Add(locale))
            {
                AddCardNamesAsync(load, locale).Forget("Card names");
            }
        }
    }

    private async Task AddCardNamesAsync(Func<string, CancellationToken, Task<IReadOnlyDictionary<string, string>>> load, string locale)
    {
        var names = await load(locale, CancellationToken.None).ConfigureAwait(true);
        if (names.Count > 0)
        {
            _cardNames[locale] = names;
            await KeyCardNamesAsync().ConfigureAwait(true);
        }
    }

    /// <summary>Names loaded after the cards were counted: the cards are found by them too (keyed on a pool thread).</summary>
    private async Task KeyCardNamesAsync()
    {
        var others = OtherCardNames();
        if (_collectionPageData is not { } data || data.Names >= others.Count)
        {
            return;
        }

        var named = await Background.RunAsync(() => data.Cards.WithNames(others)).ConfigureAwait(true);
        // A newer count already has the names loaded by then.
        if (ReferenceEquals(_collectionPageData, data))
        {
            _collectionPageData = data with { Cards = named, Names = others.Count };
            ApplyCollectionCards();
        }
    }
}
