using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Decks;
#else
namespace Hearthpulse.UI.Main.Decks;
#endif

/// <summary>The collection block under the deck list: can the main version be built, and which cards are missing.</summary>
public sealed partial class DeckDetailsViewModel
{
    /// <summary>How many missing cards the block lists; the rest are counted and named in <see cref="CollectionHelp"/>.</summary>
    internal const int MissingShown = 5;

    private DeckCollectionView _collection = DeckCollectionView.Empty;
    private IReadOnlyList<MissingCardRow> _collectionMissing = [];
    private string _collectionMore = string.Empty;
    private string _collectionHelp = string.Empty;

    /// <summary>The collection's status line, the main version's build label and its missing cards (docs/collection.md).</summary>
    public DeckCollectionView Collection { get => _collection; private set => Set(ref _collection, value); }

    /// <summary>The first missing cards of the build label, one line each; the block shows nothing of a deck without a label.</summary>
    public IReadOnlyList<MissingCardRow> CollectionMissing { get => _collectionMissing; private set => Set(ref _collectionMissing, value); }

    /// <summary>"and 3 more cards" under <see cref="CollectionMissing"/>; empty when it lists every missing card.</summary>
    public string CollectionMore { get => _collectionMore; private set => Set(ref _collectionMore, value); }

    /// <summary>
    /// What the block leaves out of sight, as the help text of its label and rows: the label with its marks, why it says
    /// so, every missing card and the sum, then the collection's status line.
    /// </summary>
    public string CollectionHelp { get => _collectionHelp; private set => Set(ref _collectionHelp, value); }

    /// <summary>Reads the block again: the deck, the collection, the card data or the client's state changed.</summary>
    internal void RefreshCollection()
    {
        CollectionRefreshes++;
        var view = _family is { } family ? _owner.DeckCollectionFor(family.Main.DeckCode) : DeckCollectionView.Empty;
        var missing = view.Build?.Missing ?? [];
        CollectionMissing = missing.Take(MissingShown).ToList();
        CollectionMore = missing.Count > MissingShown ? Loc.P("Deck.Collection.More", missing.Count - MissingShown) : string.Empty;
        CollectionHelp = view.Build is { } build
            ? string.Join(Environment.NewLine, new[] { build.Details, view.Status }.Where(line => line.Length > 0))
            : string.Empty;
        Collection = view;
    }

    /// <summary>How many times the block was read (a test counts the reads one change costs).</summary>
    internal int CollectionRefreshes { get; private set; }
}
