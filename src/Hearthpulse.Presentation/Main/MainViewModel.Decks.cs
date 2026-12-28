#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Decks;
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Decks;
using Hearthpulse.UI.Overlay;
#endif
using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>Your decks as families (merged versions), merge suggestions and the deck page.</summary>
public sealed partial class MainViewModel
{
    /// <summary>
    /// The last merge, until another family change or a history change (a saved game, deck codes filled in): the state
    /// to put back, the deck merged in (for the "Merged ..." line), the deck page shown before it (null when merged from
    /// "Your decks"), the key the kept deck had before and the family it made.
    /// </summary>
    private sealed record MergeUndo(DeckFamilySnapshot Before, string MergedName, string? PageBefore, string KeptBefore, string Result);

    private MergeUndo? _mergeUndo;

    /// <summary>
    /// True from a family change (or a history reload) until the deck list is rebuilt: the families shown are stale, so
    /// merge, "not the same", undo and the version actions wait (a double click on Merge would act on the old ones).
    /// </summary>
    private bool _decksStale;
    private IReadOnlyList<DeckFamily> _deckFamilies = [];
    private IReadOnlyList<HomeDeck> _homeDecks = [];
    private IReadOnlyList<MergeSuggestion> _mergeSuggestions = [];
    private IReadOnlyList<DeckSuggestionRow> _deckSuggestions = [];
    private DeckDetailsViewModel? _deckPage;

    /// <summary>How many builds of the deck list were applied (a test waits for the one a change started).</summary>
    internal int DeckListBuilds { get; private set; }

    /// <summary>A deck opened without a history row of its own (<see cref="OpenSampleDeck"/>); null once its page is closed.</summary>
    private DeckFamily? _sampleDeck;
    private bool _deckOpen;
    private string? _openDeckKey;
    private int _decksBuild;
    private bool _familiesWatching;
    private RelayCommand? _openDeck;
    private RelayCommand? _mergeSuggested;
    private RelayCommand? _dismissSuggested;

    /// <summary>The player asked to see a game in History (its game key).</summary>
    public event Action<string>? HistoryRequested;

    public DeckDetailsViewModel DeckPage => _deckPage ??= new DeckDetailsViewModel(this);

    /// <summary>True while the deck page replaces the Constructed page.</summary>
    public bool DeckOpen { get => _deckOpen; private set => Set(ref _deckOpen, value); }

    /// <summary>Decks that look like versions of one, for the Decks card.</summary>
    public IReadOnlyList<DeckSuggestionRow> DeckSuggestions { get => _deckSuggestions; private set => Set(ref _deckSuggestions, value); }

    /// <summary>The home page's deck banners: the three decks played last, of any format.</summary>
    public IReadOnlyList<HomeDeck> HomeDecks { get => _homeDecks; private set => Set(ref _homeDecks, value); }

    /// <summary>The rows Standard and Wild show before the player asks for every deck.</summary>
    internal const int DecksAtFirst = 5;

    private IReadOnlyList<HomeDeck> _decks = [];
    private bool _allDecks;
    private RelayCommand? _toggleAllDecks;

    /// <summary>The decks of the page's format and period, the last played first.</summary>
    public IReadOnlyList<HomeDeck> Decks
    {
        get => _decks;
        private set
        {
            if (Set(ref _decks, value))
            {
                Raise(nameof(DecksShown));
                Raise(nameof(DecksMore));
            }
        }
    }

    /// <summary>The rows on the page: the first <see cref="DecksAtFirst"/>, or every deck.</summary>
    public IReadOnlyList<HomeDeck> DecksShown => _allDecks || _decks.Count <= DecksAtFirst ? _decks : [.. _decks.Take(DecksAtFirst)];

    /// <summary>"All decks: 17" on the button under the rows, "Show less" once they are all there; empty when they fit.</summary>
    public string DecksMore => _decks.Count <= DecksAtFirst ? string.Empty : _allDecks ? Loc.T("Stats.Less") : Loc.F("Main.Ct.AllDecks", _decks.Count);

    /// <summary>Lists every deck or the first rows again: kept while the app runs, as the period is.</summary>
    public RelayCommand ToggleAllDecks => _toggleAllDecks ??= new RelayCommand(() =>
    {
        _allDecks = !_allDecks;
        Raise(nameof(DecksShown));
        Raise(nameof(DecksMore));
    });

    /// <summary>Puts the period's most played deck on the stage, or says why there is none.</summary>
    /// <param name="deck">The deck; null without one.</param>
    /// <param name="any">There are decks of the format, only not in the period.</param>
    private void ShowCtStage(DeckFamily? deck, bool any)
    {
        if (deck is null)
        {
            CtBoard.ShowEmpty(Loc.T(any ? "Stats.Ct.NoDecksInPeriod" : "Stats.Ct.NoDecksYet"), Loc.T(any ? "Stats.Ct.NoDecksInPeriodText" : "Stats.Ct.NoDecksYetText"));
            return;
        }

        CtBoard.Show(HomeDeck.StageOf(deck, _decks.First(d => d.Key == deck.Key)), record: null);
    }

    /// <summary>Opens the deck page of a family key.</summary>
    public RelayCommand OpenDeck => _openDeck ??= new RelayCommand(p =>
    {
        if (p is string key)
        {
            OpenDeckPage(key);
        }
    });

    public RelayCommand MergeSuggested => _mergeSuggested ??= new RelayCommand(p => MergeDecks(p as DeckSuggestionRow));

    public RelayCommand DismissSuggested => _dismissSuggested ??= new RelayCommand(p => DismissDecks(p as DeckSuggestionRow));

    /// <summary>Opens a deck page by family key (also used by the UI render check). False when there is no such deck.</summary>
    public bool OpenDeckPage(string key)
    {
        // The render check's made-up deck is in no history: it stays openable while its page is open, through every
        // rebuild of the deck list (new stats rebuild it, and the history does not have this deck).
        if ((_deckFamilies.FirstOrDefault(f => f.Key == key) ?? (_sampleDeck?.Key == key ? _sampleDeck : null)) is not { } family)
        {
            return false;
        }

        _openDeckKey = key;

        // A deck opens on its format's page (a Wild deck on Wild); the window moves the nav along.
        ShowConstructedFormat(ConstructedPage.FormatOf(ConstructedPage.PageOf(family.Format)));
        DeckPage.Show(family, _deckFamilies, _mergeSuggestions, ConstructedMetaFor(family.Format), _cards);
        DeckOpen = true;
        return true;
    }

    /// <summary>The families as last built, most recently played first.</summary>
    public IReadOnlyList<DeckFamily> DeckFamiliesShown => _deckFamilies;

    internal void CloseDeck()
    {
        DeckOpen = false;
        _openDeckKey = null;
        _sampleDeck = null;
    }

    /// <summary>The history, for the deck page's card columns (read on its build thread).</summary>
    internal HistoryStore History => _history;

    internal void ShowHistoryGame(string key) => HistoryRequested?.Invoke(key);

    /// <summary>
    /// The History row of a game for the deck page's link. A game older than the rows the page lists is added on top,
    /// so the link always lands on it.
    /// </summary>
    public GameRow? HistoryRowFor(string key)
    {
        if (_historyGames.FirstOrDefault(g => g.Key == key) is { } listed)
        {
            return _historyRows?.FirstOrDefault(r => r.Key == key) ?? Row(listed);
        }

        if (_history.Game(key) is not { } game)
        {
            return null;
        }

        SetHistoryGames([game, .. _historyGames]);
        return Row(game);
    }

    internal void MergeDecks(DeckSuggestionRow? pair)
    {
        if (_decksStale)
        {
            return;
        }

        var first = _deckFamilies.FirstOrDefault(f => f.Key == pair?.FirstKey);
        var second = _deckFamilies.FirstOrDefault(f => f.Key == pair?.SecondKey);
        if (first is null || second is null)
        {
            return;
        }

        // The deck the player is on (or the first of the pair) keeps its name and main version.
        var keep = _openDeckKey == second.Key ? second : first;
        var other = keep == first ? second : first;
        var keys = keep.Versions.Concat(other.Versions).Select(v => v.Key).ToList();
        var previous = _mergeUndo;
        DeckFamilySnapshot? before = null;
        var pageBefore = _openDeckKey;
        var id = FamilyChange(() =>
        {
            (var merged, before) = _history.MergeDecksUndoable(keys, keep.Main.Key, into: keep.Id);
            return merged;
        });
        if (id is not { } family)
        {
            return;
        }

        var result = DeckFamilies.FamilyPrefix + family.ToString(CultureInfo.InvariantCulture);

        // Nothing merged (already one deck): the undo of the merge that did it stays.
        _mergeUndo = before is null ? previous : new MergeUndo(before, other.Name, pageBefore, keep.Key, result);
        if (DeckOpen)
        {
            _openDeckKey = result;
        }
    }

    /// <summary>"Merged “name” into this deck" while the last merge made this family and can still be undone, else null.</summary>
    internal string? MergeUndoText(string familyKey) =>
        _mergeUndo is { } undo && undo.Result == familyKey ? DeckVersionsText.Merged(undo.MergedName) : null;

    /// <summary>Puts the families back as they were before the last merge; the deck page goes back to the deck it showed.</summary>
    internal void UndoMerge()
    {
        if (_decksStale || _mergeUndo is not { } undo)
        {
            return;
        }

        // The page goes back to the deck it showed; after a merge from "Your decks", to the deck that was kept.
        if (DeckOpen && _openDeckKey == undo.Result)
        {
            _openDeckKey = undo.PageBefore ?? undo.KeptBefore;
        }

        FamilyChange(() =>
        {
            _history.RestoreDeckFamilies(undo.Before);
            return 0;
        });
    }

    internal void DismissDecks(DeckSuggestionRow? pair)
    {
        if (_decksStale)
        {
            return;
        }

        var first = _deckFamilies.FirstOrDefault(f => f.Key == pair?.FirstKey);
        var second = _deckFamilies.FirstOrDefault(f => f.Key == pair?.SecondKey);
        if (first is not null && second is not null)
        {
            // Every version of one against every version of the other, so a later split does not bring the pair back.
            FamilyChange(() =>
            {
                _history.DismissDecks(first.Versions.Select(v => v.Key).ToList(), second.Versions.Select(v => v.Key).ToList());
                return 0;
            });
        }
    }

    internal void RenameDeck(DeckFamily? family, string? name)
    {
        if (family is null)
        {
            return;
        }

        if (family.Id is { } id)
        {
            FamilyChange(() =>
            {
                _history.RenameDeckFamily(id, name);
                return id;
            });
        }
        else if (!string.IsNullOrWhiteSpace(name) && name.Trim() != family.Name)
        {
            // A lone version gets a family of one to hold its name.
            var created = FamilyChange(() => _history.MergeDecks([family.Main.Key], name, family.Main.Key));
            if (created is { } fresh)
            {
                _openDeckKey = DeckFamilies.FamilyPrefix + fresh.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    internal void SetMainVersion(DeckFamily? family, string? versionKey)
    {
        if (!_decksStale && family?.Id is { } id && versionKey is not null)
        {
            FamilyChange(() =>
            {
                _history.SetDeckFamilyMain(id, versionKey);
                return id;
            });
        }
    }

    internal void SplitVersion(DeckFamily? family, string? versionKey)
    {
        if (_decksStale || family is null || versionKey is null || family.Versions.Count < 2)
        {
            return;
        }

        // The page stays on the family, or on the one version left when the family is dissolved.
        var rest = family.Versions.Where(v => v.Key != versionKey).ToList();
        FamilyChange(() =>
        {
            _history.SplitDeck(versionKey);
            return 0;
        });
        if (rest.Count == 1 && _openDeckKey == family.Key)
        {
            _openDeckKey = rest[0].Key;
        }
    }

    /// <summary>
    /// Runs a family change on the history; the change event rebuilds the decks. Null when it failed. Any change ends the
    /// undo of the last merge (a merge sets a new one after this).
    /// </summary>
    private long? FamilyChange(Func<long> change)
    {
        _mergeUndo = null;
        try
        {
            return change();
        }
        catch (Exception ex)
        {
            Diag.Error("Deck family change failed", ex);
            return null;
        }
    }

    /// <summary>Rebuilds the deck list, suggestions, overall matchups and the open deck page from the loaded games.</summary>
    /// <remarks>Also the <c>DeckFamiliesChanged</c> handler (Action), so the task is let go here.</remarks>
    private void RebuildDecks()
    {
        if (!DeferStatsUntilShown || _statsCards is not null)
        {
            BuildDeckListAsync().Forget("Deck list build");
        }
    }

    private async Task BuildDeckListAsync()
    {
        if (!_familiesWatching)
        {
            _familiesWatching = true;
            _history.DeckFamiliesChanged += RebuildDecks;

            // A saved game or filled-in deck codes can move versions into a family: an older snapshot would lose them.
            _history.Changed += () => _mergeUndo = null;
        }

        var build = ++_decksBuild;
        _decksStale = true;
        var homeOnly = !NeedsStats(StatsPage.Constructed);
        var (games, format, period) = (_homeDeckGames ?? _allGames, _ctFormat, _ctPeriod);
        try
        {
            var data = await Background.RunAsync(() =>
            {
                var versions = DeckFamilies.Versions(games);
                var families = DeckFamilies.Build(versions, _history.DeckFamilies());
                if (homeOnly)
                {
                    // The overview needs the full records and family keys, but no merge suggestions or format table.
                    IReadOnlyList<MergeSuggestion> none = [];
                    IReadOnlyList<DeckFamily> noRows = [];
                    return (Families: families, Suggestions: none, Shown: noRows, ShownSuggestions: none, Any: false);
                }

                var suggestions = DeckFamilies.Suggest(families, _history.DismissedDeckPairs());

                // The Standard and Wild pages list only their format's decks of the period, with its games; the deck page
                // still sees every family whole.
                var all = ConstructedPage.Decks(families, format);
                var played = new HashSet<GameRecord>(StatsFilter.Apply(games, period, DateTime.Now), ReferenceEqualityComparer.Instance);
                return (Families: families, Suggestions: suggestions, Shown: DeckFamilies.In(all, played), ShownSuggestions: ConstructedPage.Suggestions(suggestions, format), Any: all.Count > 0);
            }).ConfigureAwait(true);
            if (build != _decksBuild)
            {
                return;
            }

            _deckFamilies = data.Families;
            _mergeSuggestions = data.Suggestions;
            _decksStale = false;
            HomeDecks = HomeDeck.Latest(data.Families, ClassHero, _cards);
            if (homeOnly)
            {
                DeckListBuilds++;
                return;
            }

            Decks = HomeDeck.Latest(data.Shown, ClassHero, _cards, int.MaxValue, versions: true);
            ShowCtStage(ConstructedPage.SpotlightDeck(data.Shown, format), data.Any);
            DeckSuggestions = data.ShownSuggestions.Select(s => new DeckSuggestionRow(
                    s.First.Key,
                    s.Second.Key,
                    $"{s.First.Name} + {s.Second.Name}",
                    DeckVersionsText.SuggestionDetail(s.Overlap, s.SameDeckId, s.SimilarNames)))
                .ToList();

            if (DeckOpen && _openDeckKey is { } key && !OpenDeckPage(key))
            {
                CloseDeck();
            }

            DeckListBuilds++;
        }
        catch (Exception ex)
        {
            Diag.Error("Deck list build failed", ex);
            if (build == _decksBuild)
            {
                _decksStale = false;
            }
        }
    }
}
