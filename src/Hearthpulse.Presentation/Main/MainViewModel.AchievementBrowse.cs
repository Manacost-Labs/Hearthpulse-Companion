#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using System.Globalization;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Progression;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

public sealed partial class MainViewModel
{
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
