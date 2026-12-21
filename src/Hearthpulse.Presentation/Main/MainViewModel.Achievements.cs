#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Progression;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The achievements page: overall progress and per-category bars, optional tracked achievements, status filters
/// (All / Completed / In progress / Not started), search across the journal, and the section browse list.
/// </summary>
public sealed partial class MainViewModel
{
    public const string AchievementFilterAll = "all";
    public const string AchievementFilterCompleted = "completed";
    public const string AchievementFilterInProgress = "in_progress";
    public const string AchievementFilterNotStarted = "not_started";

    internal const int AchievementListLength = 12;
    internal const int MaxSearchMatches = 200;

    private const string GlyphConfirmed = "\U000F05E0";
    private const string GlyphSaved = "\U000F02DA";
    private const string GlyphUnsupported = "\U000F002A";
    private const string GlyphNone = "\U000F0538";
    private const string GlyphWaiting = "\U000F051F";
    private const string GlyphFailed = "\U000F05D6";

    private static readonly (string Key, string LocKey)[] FilterChoices =
    [
        (AchievementFilterAll, "Achievements.Filter.All"),
        (AchievementFilterCompleted, "Achievements.Filter.Completed"),
        (AchievementFilterInProgress, "Achievements.Filter.InProgress"),
        (AchievementFilterNotStarted, "Achievements.Filter.NotStarted"),
    ];

    private AchievementBook? _achievementBook;
    private bool _achievementsReadable = HearthstoneMemory.IsSupported;
    private AchievementsData? _achievementsData;
    private bool _achievementsWanted;
    private bool _achievementsFailed;
    private int _achievementsBuild;
    private int _achievementCategory;
    private int _achievementSubcategory;
    private string _achievementFilter = AchievementFilterAll;
    private string _achievementSearch = string.Empty;
    private AchievementSummaryView _achievementSummary = AchievementSummaryView.Empty;
    private IReadOnlyList<AchievementRecentRow> _recentAchievementRows = [];
    private IReadOnlyList<MetaChoice> _achievementFilters = [];
    private IReadOnlyList<MetaChoice> _achievementCategories = [];
    private SyncList<AchievementSubcategoryRow> _achievementSubcategories = [];
    private IReadOnlyList<object> _achievementBrowseRows = [];
    private string _achievementBrowseCount = string.Empty;
    private string _achievementBrowseEmptyText = string.Empty;
    private int _trackedMissing;
    private RelayCommand? _toggleAchievementStar;
    private RelayCommand? _showAchievementCategory;
    private RelayCommand? _showAchievementSubcategory;
    private RelayCommand? _setAchievementFilter;
    private RelayCommand? _clearAchievementSearch;
    private RelayCommand? _retryAchievements;

    public bool AchievementsReadable
    {
        get => _achievementsReadable;
        set
        {
            if (Set(ref _achievementsReadable, value))
            {
                RaiseAchievementsStatus();
            }
        }
    }

    internal AchievementBook? AchievementBookShown => _achievementBook;

    internal Task AchievementsWork { get; private set; } = Task.CompletedTask;

    internal Action<AppSettings> SaveSettings { get; init; } = static settings => settings.Save();

    public void SetAchievements(AchievementBook? book, bool readFailing = false)
    {
        if (_achievementsReadFailing != readFailing)
        {
            _achievementsReadFailing = readFailing;
            RaiseAchievementsStatus();
        }

        if (ReferenceEquals(book, _achievementBook))
        {
            return;
        }

        _achievementBook = book;
        _achievementsFailed = false;
        RaiseAchievementsStatus();
        WrappedBookChanged();
        if (_achievementsWanted)
        {
            BuildAchievements();
        }
        else
        {
            _achievementsData = null;
        }
    }

    public bool HasAchievementBook => _achievementBook is not null;

    public bool AchievementsSaved => _achievementBook is { Confirmed: false };

    public LibraryStatus? AchievementsStatusLine
    {
        get
        {
            if (_achievementBook is not { } book)
            {
                return null;
            }

            var read = book.ReadAt.Kind == DateTimeKind.Local ? book.ReadAt : DateTime.SpecifyKind(book.ReadAt, DateTimeKind.Utc).ToLocalTime();
            if (book.Confirmed)
            {
                return new LibraryStatus(GlyphConfirmed,
                    Loc.F("Achievements.Status.Confirmed", Loc.F(read.Date == DateTime.Today ? "Collection.When.Today" : "Collection.When.Date", read)), Saved: false);
            }

            return new LibraryStatus(GlyphSaved,
                Loc.F(!_achievementsReadable ? "Achievements.Status.SavedUnsupported" : AchievementsReadOff ? "Achievements.Status.SavedOff"
                    : HearthstoneRunning && _achievementsReadFailing ? "Achievements.Status.SavedReadFailing"
                    : HearthstoneRunning ? "Achievements.Status.SavedNotRead" : "Achievements.Status.Saved",
                    Loc.F("Collection.When.Date", read)), Saved: true);
        }
    }

    public bool AchievementsShown => _achievementsData is not null;

    public double AchievementsGraphicsOpacity => AchievementsSaved ? DeckBuildView.SavedOpacity : 1;

    public AchievementSummaryView AchievementSummary { get => _achievementSummary; private set => Set(ref _achievementSummary, value); }

    public SyncList<AchievementRow> TrackedAchievementRows { get; } = [];

    public string TrackedAchievementsCount => Loc.F("Achievements.Tracked.Count", Settings.TrackedAchievements.Count, AppSettings.MaxTrackedAchievements);

    public bool TrackedAchievementsFull => Settings.TrackedAchievements.Count >= AppSettings.MaxTrackedAchievements;

    public string TrackedAchievementsFullText => Loc.F("Achievements.Tracked.Full", AppSettings.MaxTrackedAchievements);

    public string TrackedAchievementsMissing => _trackedMissing > 0 ? Loc.P("Achievements.Tracked.Missing", _trackedMissing) : string.Empty;

    public bool HasTrackedAchievementsMissing => _trackedMissing > 0;

    public bool TrackedAchievementsEmpty => Settings.TrackedAchievements.Count == 0;

    public bool TrackedAchievementsShown => !TrackedAchievementsEmpty;

    public IReadOnlyList<AchievementRecentRow> RecentAchievementRows { get => _recentAchievementRows; private set => Set(ref _recentAchievementRows, value); }

    public IReadOnlyList<MetaChoice> AchievementFilters { get => _achievementFilters; private set => Set(ref _achievementFilters, value); }

    public string AchievementFilterKey => _achievementFilter;

    public string AchievementSearch
    {
        get => _achievementSearch;
        set
        {
            var next = value ?? string.Empty;
            if (Set(ref _achievementSearch, next))
            {
                Raise(nameof(AchievementSearching));
                ShowAchievementBrowse(autoPickSubcategory: false);
            }
        }
    }

    public bool AchievementSearching => _achievementSearch.Trim().Length > 0;

    public IReadOnlyList<MetaChoice> AchievementCategories { get => _achievementCategories; private set => Set(ref _achievementCategories, value); }

    public IReadOnlyList<AchievementSubcategoryRow> AchievementSubcategories => _achievementSubcategories;

    public bool AchievementSubcategoriesShown
    {
        get
        {
            if (AchievementSearching || _achievementSubcategories.Count == 0)
            {
                return false;
            }

            if (_achievementSubcategories.Count > 1)
            {
                return true;
            }

            var categoryName = _achievementsData?.Categories.GetValueOrDefault(_achievementCategory)?.Name ?? string.Empty;
            return !string.Equals(_achievementSubcategories[0].Title, categoryName, StringComparison.Ordinal);
        }
    }

    public IReadOnlyList<object> AchievementBrowseRows { get => _achievementBrowseRows; private set => Set(ref _achievementBrowseRows, value); }

    public bool AchievementBrowseEmpty => _achievementBrowseRows.Count == 0;

    public string AchievementBrowseCount { get => _achievementBrowseCount; private set => Set(ref _achievementBrowseCount, value); }

    public string AchievementBrowseEmptyText { get => _achievementBrowseEmptyText; private set => Set(ref _achievementBrowseEmptyText, value); }

    public RelayCommand ToggleAchievementStar => _toggleAchievementStar ??= new RelayCommand(p =>
    {
        if (KeyOf(p) is { } head)
        {
            ToggleAchievement(head);
        }
    });

    public RelayCommand ShowAchievementCategory => _showAchievementCategory ??= new RelayCommand(p =>
    {
        if (KeyOf(p) is { } id)
        {
            var changed = id != _achievementCategory;
            _achievementCategory = id;
            if (changed)
            {
                _achievementSubcategory = 0;
            }

            if (AchievementSearching)
            {
                _achievementSearch = string.Empty;
                Raise(nameof(AchievementSearch));
                Raise(nameof(AchievementSearching));
            }

            ShowAchievementSummary();
            ShowAchievementBrowse(autoPickSubcategory: true);
        }
    });

    public RelayCommand ShowAchievementSubcategory => _showAchievementSubcategory ??= new RelayCommand(p =>
    {
        if (KeyOf(p) is { } id && id != _achievementSubcategory)
        {
            _achievementSubcategory = id;
            ShowAchievementBrowse(autoPickSubcategory: false);
        }
    });

    public RelayCommand SetAchievementFilter => _setAchievementFilter ??= new RelayCommand(p =>
    {
        if (p is string key && FilterChoices.Any(f => f.Key == key) && !string.Equals(key, _achievementFilter, StringComparison.Ordinal))
        {
            _achievementFilter = key;
            Raise(nameof(AchievementFilterKey));
            UpdateAchievementFilterChoices();
            ShowAchievementBrowse(autoPickSubcategory: true);
        }
    });

    public RelayCommand ClearAchievementSearch => _clearAchievementSearch ??= new RelayCommand(() => AchievementSearch = string.Empty);

    internal int ShownAchievementCategory => _achievementCategory;

    internal int ShownAchievementSubcategory => _achievementSubcategory;

    internal void ToggleAchievement(int headId)
    {
        var tracked = Settings.TrackedAchievements;
        if (tracked.Contains(headId))
        {
            Settings.TrackedAchievements = [.. tracked.Where(id => id != headId)];
        }
        else if (tracked.Count < AppSettings.MaxTrackedAchievements && _achievementBook?.Chain(headId) is { } chain
                 && chain is not { Hidden: true, Completed: false })
        {
            Settings.TrackedAchievements = [.. tracked, headId];
        }
        else
        {
            return;
        }

        SaveSettings(Settings);
        ShowTrackedAchievements(reuse: true);
        UpdateAchievementStars();
    }

    partial void AchievementsPageShown()
    {
        _achievementsWanted = true;
        if (_achievementBook is not null && !ReferenceEquals(_achievementsData?.Book, _achievementBook))
        {
            BuildAchievements();
        }
    }

    partial void RebuildAchievementsPage()
    {
        if (_achievementsData is not null)
        {
            ShowAchievementRows();
        }

        RaiseAchievementsStatus();
    }

    partial void HearthstoneRunningChanged()
    {
        RaiseAchievementsStatus();
    }

    private void BuildAchievements()
    {
        var build = ++_achievementsBuild;
        _achievementsFailed = false;
        if (_achievementBook is not { } book)
        {
            _achievementsData = null;
            ShowAchievementRows();
            RaiseAchievementsStatus();
            return;
        }

        RaiseAchievementsStatus();
        AchievementsWork = BuildAchievementsAsync(book, build);
    }

    private async Task BuildAchievementsAsync(AchievementBook book, int build)
    {
        try
        {
            var data = await Background.RunAsync(() => AchievementsData.Of(book)).ConfigureAwait(true);
            if (build != _achievementsBuild)
            {
                return;
            }

            _achievementsData = data;
            ShowAchievementRows();
            RaiseAchievementsStatus();
        }
        catch (Exception ex)
        {
            Diag.Error("Achievements page not built", ex);
            if (build == _achievementsBuild)
            {
                _achievementsFailed = true;
                RaiseAchievementsStatus();
            }
        }
    }

    private void ShowAchievementRows()
    {
        UpdateAchievementFilterChoices();
        if (_achievementsData is not { } data)
        {
            AchievementSummary = AchievementSummaryView.Empty;
            RecentAchievementRows = [];
            AchievementCategories = [];
            _achievementSubcategories.Clear();
            AchievementBrowseRows = [];
            AchievementBrowseCount = string.Empty;
            AchievementBrowseEmptyText = Loc.T("Achievements.Browse.Empty");
            TrackedAchievementRows.Sync([]);
            _trackedMissing = 0;
            RaiseAchievementBlocks();
            return;
        }

        var categories = data.Book.Categories;
        if (!categories.Any(c => c.Id == _achievementCategory))
        {
            _achievementCategory = categories.Count > 0 ? categories[0].Id : 0;
            _achievementSubcategory = 0;
        }

        ShowAchievementSummary();
        RecentAchievementRows = [.. data.Recent.Select(c => RecentRow(data, c))];
        ShowTrackedAchievements(reuse: false);
        ShowAchievementBrowse(autoPickSubcategory: false);
    }

    private void UpdateAchievementFilterChoices() =>
        AchievementFilters = [.. FilterChoices.Select(f => new MetaChoice(f.Key, Loc.T(f.LocKey), string.Equals(f.Key, _achievementFilter, StringComparison.Ordinal)))];

    private void ShowAchievementSummary()
    {
        if (_achievementsData is not { } data)
        {
            return;
        }

        var opacity = AchievementsGraphicsOpacity;
        var summary = data.Book.Summary;
        var completedShare = AchShare(summary.Completed, summary.Total);
        AchievementSummary = new AchievementSummaryView(
            summary.PointsEarned.ToString("N0", CultureInfo.CurrentCulture),
            Loc.F("Achievements.PointsOf", summary.PointsTotal),
            completedShare,
            Loc.F("Achievements.Completed", summary.Completed, summary.Total),
            Loc.F("Achievements.CompletedShare", completedShare.ToString("P0", CultureInfo.CurrentCulture)),
            [.. summary.Categories.Select(c =>
            {
                var catShare = AchShare(c.Completed, c.Total);
                return new AchievementCategoryRow(
                    c.Category.Id.ToString(CultureInfo.InvariantCulture),
                    c.Category.Name,
                    CategoryGlyph(c.Category.Icon),
                    Loc.F("Achievements.Category.Line", c.Completed, c.Total, catShare.ToString("P0", CultureInfo.CurrentCulture)),
                    Loc.F("Achievements.Category.Points", c.PointsEarned, c.PointsTotal),
                    catShare,
                    !AchievementSearching && c.Category.Id == _achievementCategory,
                    Loc.F("Achievements.Category.A11y", c.Category.Name, c.PointsEarned, c.PointsTotal, c.Completed, c.Total),
                    opacity)
                {
                    Art = CategoryArt(c.Category.Icon),
                };
            })],
            opacity);
    }

    private void ShowTrackedAchievements(bool reuse)
    {
        var rows = new List<AchievementRow>();
        var missing = 0;
        if (_achievementsData is { } data)
        {
            foreach (var head in Settings.TrackedAchievements)
            {
                if (data.Book.Chain(head) is not { } chain)
                {
                    missing++;
                    continue;
                }

                rows.Add((reuse ? TrackedAchievementRows.FirstOrDefault(r => r.HeadId == head) : null) ?? Row(data, chain));
            }
        }

        TrackedAchievementRows.Sync(rows);
        _trackedMissing = missing;
        Raise(nameof(TrackedAchievementsCount));
        Raise(nameof(TrackedAchievementsFull));
        Raise(nameof(TrackedAchievementsFullText));
        Raise(nameof(TrackedAchievementsMissing));
        Raise(nameof(HasTrackedAchievementsMissing));
        Raise(nameof(TrackedAchievementsEmpty));
        Raise(nameof(TrackedAchievementsShown));
    }

    private void ShowAchievementBrowse(bool autoPickSubcategory)
    {
        if (_achievementsData is not { } data)
        {
            return;
        }

        var categories = data.Book.Categories;
        if (!categories.Any(c => c.Id == _achievementCategory))
        {
            _achievementCategory = categories.Count > 0 ? categories[0].Id : 0;
            _achievementSubcategory = 0;
        }

        var subcategories = data.Book.Subcategories.Where(s => s.CategoryId == _achievementCategory).ToList();
        if (!subcategories.Exists(s => s.Id == _achievementSubcategory))
        {
            _achievementSubcategory = subcategories.Count > 0 ? subcategories[0].Id : 0;
        }

        if (autoPickSubcategory && !AchievementSearching && !string.Equals(_achievementFilter, AchievementFilterAll, StringComparison.Ordinal)
            && (!data.BySubcategory.TryGetValue(_achievementSubcategory, out var currentChains) || !currentChains.Any(c => MatchesFilter(c, _achievementFilter))))
        {
            var withMatch = subcategories.FirstOrDefault(s => data.BySubcategory.TryGetValue(s.Id, out var list) && list.Any(c => MatchesFilter(c, _achievementFilter)));
            if (withMatch is not null)
            {
                _achievementSubcategory = withMatch.Id;
            }
        }

        var opacity = AchievementsGraphicsOpacity;
        AchievementCategories = [.. categories.Select(c => new MetaChoice(c.Id.ToString(CultureInfo.InvariantCulture), c.Name, !AchievementSearching && c.Id == _achievementCategory))];
        var choices = subcategories.Select(s =>
        {
            var (completed, total) = data.Counts.GetValueOrDefault(s.Id);
            return new AchievementSubcategoryRow(
                s.Id.ToString(CultureInfo.InvariantCulture),
                s.Name,
                Loc.F("Achievements.Fraction", completed, total),
                AchShare(completed, total),
                s.Id == _achievementSubcategory,
                Loc.F("Achievements.Browse.SubA11y", s.Name, completed, total),
                Loc.F("Achievements.Browse.Chip", s.Name, completed, total),
                opacity);
        }).ToList();
        if (choices.Count > 0 && (_achievementSubcategories.Count == 0 || !string.Equals(_achievementSubcategories[0].Key, choices[0].Key, StringComparison.Ordinal)))
        {
            _achievementSubcategories = new SyncList<AchievementSubcategoryRow>(choices);
            Raise(nameof(AchievementSubcategories));
        }
        else
        {
            _achievementSubcategories.Sync(choices);
        }

        ShowAchievementSummary();

        var rows = new List<object>();
        var matchedChains = 0;
        var query = _achievementSearch.Trim();
        if (query.Length > 0)
        {
            var hits = data.Book.Chains
                .Where(c => MatchesFilter(c, _achievementFilter) && data.MatchesQuery(c, query))
                .ToList();
            matchedChains = hits.Count;
            if (string.Equals(_achievementFilter, AchievementFilterInProgress, StringComparison.Ordinal))
            {
                hits = [.. OrderInProgress(hits)];
            }

            var currentPath = string.Empty;
            foreach (var chain in hits.Take(MaxSearchMatches))
            {
                var path = data.PathOf(chain.CategoryId, chain.SubcategoryId);
                if (!string.Equals(path, currentPath, StringComparison.Ordinal))
                {
                    currentPath = path;
                    if (path.Length > 0)
                    {
                        rows.Add(new AchievementSectionRow(path));
                    }
                }

                rows.Add(Row(data, chain));
            }
        }
        else if (data.BySubcategory.TryGetValue(_achievementSubcategory, out var chains))
        {
            var filtered = chains.Where(c => MatchesFilter(c, _achievementFilter)).ToList();
            matchedChains = filtered.Count;
            if (string.Equals(_achievementFilter, AchievementFilterInProgress, StringComparison.Ordinal))
            {
                foreach (var chain in OrderInProgress(filtered))
                {
                    rows.Add(Row(data, chain));
                }
            }
            else
            {
                var section = -1;
                foreach (var chain in filtered)
                {
                    if (chain.SectionId != section)
                    {
                        section = chain.SectionId;
                        if (data.Sections.TryGetValue(section, out var s) && s.Name.Length > 0)
                        {
                            rows.Add(new AchievementSectionRow(s.Name));
                        }
                    }

                    rows.Add(Row(data, chain));
                }
            }
        }

        AchievementBrowseRows = rows;
        AchievementBrowseCount = matchedChains > 0 ? Loc.P("Achievements.Browse.Found", matchedChains) : string.Empty;
        AchievementBrowseEmptyText = query.Length > 0 ? Loc.F("Achievements.Browse.SearchEmpty", query)
            : !string.Equals(_achievementFilter, AchievementFilterAll, StringComparison.Ordinal) ? Loc.T("Achievements.Browse.FilterEmpty")
            : Loc.T("Achievements.Browse.Empty");
        UpdateAchievementStars();
        RaiseAchievementBlocks();
    }

    internal static bool MatchesFilter(AchievementChain chain, string filter) => filter switch
    {
        AchievementFilterCompleted => chain.Completed,
        AchievementFilterInProgress => IsChainInProgress(chain),
        AchievementFilterNotStarted => !chain.Completed && !IsChainInProgress(chain),
        _ => true,
    };

    private static bool IsChainInProgress(AchievementChain chain) =>
        !chain.Completed && (chain.CompletedTiers > 0 || (!chain.Hidden && chain.Progress > 0));

    private static IEnumerable<AchievementChain> OrderInProgress(IEnumerable<AchievementChain> chains) =>
        chains.OrderByDescending(c => c.Quota > 0 && !c.Hidden ? (double)c.Progress / c.Quota : 0)
            .ThenByDescending(c => c.CompletedTiers)
            .ThenBy(c => c.HeadId);

    private void UpdateAchievementStars()
    {
        var tracked = Settings.TrackedAchievements.ToHashSet();
        var room = tracked.Count < AppSettings.MaxTrackedAchievements;
        foreach (var row in TrackedAchievementRows.Concat(_achievementBrowseRows.OfType<AchievementRow>()))
        {
            row.SetStar(tracked.Contains(row.HeadId), room);
        }
    }

    private AchievementRow Row(AchievementsData data, AchievementChain chain) =>
        new(chain, data.PathOf(chain.CategoryId, chain.SubcategoryId), data.Book.Gains.GetValueOrDefault(chain.HeadId), AchievementsGraphicsOpacity);

    private static AchievementRecentRow RecentRow(AchievementsData data, CompletedAchievement done)
    {
        var chain = data.Book.Chain(done.HeadId);
        var path = chain is null ? string.Empty : data.PathOf(chain.CategoryId, chain.SubcategoryId);
        var muted = done.Achievement.Name.Length == 0;
        var title = muted ? Loc.T("Achievements.Hidden") : done.Achievement.Name;
        var local = done.CompletedAt.ToLocalTime();
        var date = Loc.F(local.Year == DateTime.Today.Year ? "Achievements.Gain.Date" : "Achievements.Gain.DateYear", local);
        var points = Loc.P("Wrapped.Ach.Points", done.Achievement.Points);
        return new AchievementRecentRow(title, muted, path, date, points,
            string.Join(Environment.NewLine, new[] { title, path, Loc.F("Achievements.CompletedOn", local), points }.Where(l => l.Length > 0)));
    }

    private void RaiseAchievementsStatus()
    {
        Raise(nameof(HasAchievementBook));
        Raise(nameof(AchievementsSaved));
        Raise(nameof(AchievementsStatusLine));
        Raise(nameof(AchievementsEmpty));
        Raise(nameof(AchievementsEmptyGlyph));
        Raise(nameof(AchievementsEmptyShown));
        Raise(nameof(AchievementsFailed));
        Raise(nameof(AchievementsShown));
        Raise(nameof(AchievementsGraphicsOpacity));
    }

    private void RaiseAchievementBlocks()
    {
        Raise(nameof(AchievementBrowseEmpty));
        Raise(nameof(AchievementSubcategoriesShown));
        Raise(nameof(AchievementSearching));
    }

    internal static string CategoryGlyph(string icon) => icon switch
    {
        "general" => "\U000F01A5",
        "gameplay" => "\U000F0787",
        "collection" => "\U000F0639",
        "adventures" => "\U000F034D",
        "game_modes" => "\U000F0297",
        _ => "\U000F0538",
    };

    internal static string CategoryArt(string icon) => icon switch
    {
        "gameplay" => "standard",
        "collection" => "collection",
        "adventures" => "journal",
        "game_modes" => "battlegrounds",
        "general" => "achievements-progress",
        _ => "achievements",
    };

    private static double AchShare(long part, long whole) => whole > 0 ? Math.Clamp((double)part / whole, 0, 1) : 0;

    private static int? KeyOf(object? parameter) => parameter switch
    {
        int id => id,
        string text when int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) => id,
        AchievementRow row => row.HeadId,
        _ => null,
    };

    private sealed class AchievementsData
    {
        private AchievementsData(AchievementBook book)
        {
            Book = book;
            Categories = book.Categories.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First());
            Subcategories = book.Subcategories.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
            Sections = book.Sections.GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First());
            BySubcategory = book.Chains.GroupBy(c => c.SubcategoryId).ToDictionary(g => g.Key, g => (IReadOnlyList<AchievementChain>)[.. g]);
            Counts = BySubcategory.ToDictionary(p => p.Key, p => (p.Value.Sum(c => c.CompletedTiers), p.Value.Sum(c => c.Tiers.Count)));
            Recent = book.RecentlyCompleted(AchievementListLength);
            _ = book.Summary;
        }

        public AchievementBook Book { get; }

        public IReadOnlyDictionary<int, AchievementCategory> Categories { get; }

        public IReadOnlyDictionary<int, AchievementSubcategory> Subcategories { get; }

        public IReadOnlyDictionary<int, AchievementSection> Sections { get; }

        public IReadOnlyDictionary<int, IReadOnlyList<AchievementChain>> BySubcategory { get; }

        public IReadOnlyDictionary<int, (int Completed, int Total)> Counts { get; }

        public IReadOnlyList<CompletedAchievement> Recent { get; }

        public static AchievementsData Of(AchievementBook book) => new(book);

        public bool MatchesQuery(AchievementChain chain, string query)
        {
            var secret = chain is { Hidden: true, Completed: false };
            if (!secret)
            {
                if (chain.Current.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                    || AchievementText.Describe(chain.Current).Contains(query, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return (Sections.TryGetValue(chain.SectionId, out var section) && section.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                || (Subcategories.TryGetValue(chain.SubcategoryId, out var sub) && sub.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                || (Categories.TryGetValue(chain.CategoryId, out var cat) && cat.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        public string PathOf(int categoryId, int subcategoryId)
        {
            var category = Categories.GetValueOrDefault(categoryId)?.Name ?? string.Empty;
            var subcategory = Subcategories.GetValueOrDefault(subcategoryId)?.Name ?? string.Empty;
            return subcategory.Length == 0 || string.Equals(subcategory, category, StringComparison.Ordinal) ? category
                : category.Length == 0 ? subcategory
                : Loc.F("Achievements.Path", category, subcategory);
        }
    }
}
