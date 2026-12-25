using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// The lobby's tribes the Library is filtered by (a click on a tribe's head adds it or takes it off; no tribe or every
/// tribe of the lobby chosen shows them all), and the season's tribes the lobby panel checks the lobby against.
/// </summary>
public sealed partial class OverlayViewModel
{
    /// <summary>Fewest pool minions of a tribe for it to be in this season's rotation: a tribe the pool keeps two of is not.</summary>
    internal const int SeasonTribeMinions = 5;

    private IReadOnlyList<string> _selectedTribes = [];
    private CardDb? _seasonCards;
    private IReadOnlyList<string> _seasonTribes = [];
    private RelayCommand? _selectTribe;

    /// <summary>The tribes the "Library" lists (<c>Races.ById</c> keys) in the lobby's order; empty for every tribe ("All").</summary>
    public IReadOnlyList<string> SelectedTribes { get => _selectedTribes; private set => Set(ref _selectedTribes, value); }

    /// <summary>
    /// A tribe's head in the Library (the tribe key as parameter) adds its tribe to the minion pool's filter or takes it off; an empty key
    /// clears the filter, and so does choosing every tribe of the lobby. With no tier on show it opens at the player's.
    /// </summary>
    public RelayCommand SelectTribe => _selectTribe ??= new RelayCommand(p =>
    {
        var key = p as string ?? string.Empty;
        SelectedTribes = key.Length == 0 ? []
            : SelectedTribes.Contains(key) ? [.. SelectedTribes.Where(t => t != key)]
            : [.. SelectedTribes.Append(key)];
        if (SelectedTiers.Count == 0 && SelectedTribes.Count > 0 && _bg is { } bg)
        {
            SelectedTiers = [Math.Max(1, bg.TechLevel)];
            RebuildTiers();
        }

        KeepLobbyTribes();
        RebuildBrowser();
        RefreshPool();
    });

    /// <summary>A new lobby drops the chosen tribes it lacks; every tribe of the lobby chosen one by one is no filter.</summary>
    private void KeepLobbyTribes()
    {
        var races = _bg?.Races ?? [];
        if (SelectedTribes.Count > 0 && races.Count > 0)
        {
            var kept = races.Where(SelectedTribes.Contains).ToList();
            if (kept.Count == races.Count)
            {
                SelectedTribes = [];
            }
            else if (!kept.SequenceEqual(SelectedTribes))
            {
                SelectedTribes = kept;
            }
        }
    }

    /// <summary>
    /// The tribes of this season's pool: every tribe with at least <see cref="SeasonTribeMinions"/> pool minions, in key
    /// order (amalgams count for none). Worked out once per card data.
    /// </summary>
    private IReadOnlyList<string> SeasonTribes(CardDb cards)
    {
        if (!ReferenceEquals(cards, _seasonCards))
        {
            _seasonCards = cards;
            _seasonTribes = SeasonTribesOf(cards.BattlegroundsMinions.Select(c => c.Races));
        }

        return _seasonTribes;
    }

    /// <summary>The tribes at least <see cref="SeasonTribeMinions"/> of these minions have (each minion's tribes once), in key order.</summary>
    internal static IReadOnlyList<string> SeasonTribesOf(IEnumerable<IReadOnlyList<string>> minionRaces) =>
    [
        .. minionRaces
            .SelectMany(races => races.Distinct(StringComparer.Ordinal))
            .Where(r => r is not ("ALL" or BgIconSet.Mixed) && BgIconSet.Tribe(r) is not null)
            .GroupBy(r => r, StringComparer.Ordinal)
            .Where(g => g.Count() >= SeasonTribeMinions)
            .Select(g => g.Key)
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>Whether a minion with these tribes belongs in the list while tribes are chosen.</summary>
    private bool InChosenTribe(IReadOnlyList<string> races) =>
        SelectedTribes.Count == 0 || races.Contains("ALL") || races.Any(SelectedTribes.Contains);
}
