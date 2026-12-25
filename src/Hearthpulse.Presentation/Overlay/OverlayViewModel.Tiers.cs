using Hearthpulse.Core.Battlegrounds;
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
/// The minion pool's tier shields and its list of cards, two in a line: the player's pinned minions first, then the lobby's
/// minions of the tiers on show, one group per tribe, by tier and then by name within a group. A click on a tribe's head
/// filters the list by it.
/// </summary>
public sealed partial class OverlayViewModel
{
    private SyncList<object> _browserLines = new();

    /// <summary>
    /// <see cref="Browser"/> as one flat list of heads and lines of two cards, which the view virtualizes and which changes
    /// in place: all seven tiers of a lobby are some 230 cards, and building them all on each click took about half a
    /// second (review of P2, m1). Between them stand the heads of the tribes the filter leaves out.
    /// </summary>
    public IReadOnlyList<object> BrowserLines => _browserLines;

    /// <summary>Shows <paramref name="groups"/> in the Library, as groups and as the flat list the view draws.</summary>
    private void ShowBrowser(IReadOnlyList<(BrowserHead Head, IReadOnlyList<BrowserCard> Cards)> groups)
    {
        Browser = [.. groups.Where(g => g.Cards.Count > 0).Select(g => new BrowserGroup(g.Head.Title, g.Cards) { Tribe = g.Head.Tribe, Pinned = g.Head.Pinned })];
        var lines = new List<object>();
        for (var i = 0; i < groups.Count; i++)
        {
            var (head, cards) = groups[i];
            lines.Add(head);
            for (var c = 0; c < cards.Count; c += 2)
            {
                lines.Add(new BrowserPair(cards[c], c + 1 < cards.Count ? cards[c + 1] : null, i));
            }
        }

        Sync(ref _browserLines, nameof(BrowserLines), lines);
    }

    /// <summary>
    /// The head of a tribe of the known lobby, a filter: chosen, left out by the filter (<see cref="BrowserHead.Folded"/>)
    /// or, without one, neither.
    /// </summary>
    private BrowserHead FilterHead(string race, int count)
    {
        var title = ToTribeIcon(race).Plural;
        var chosen = SelectedTribes.Contains(race);
        var folded = SelectedTribes.Count > 0 && !chosen;
        return new BrowserHead(title, race, Pinned: false, count)
        {
            CanFilter = true,
            Chosen = chosen,
            Folded = folded,
            Tip = Loc.F(chosen ? "Overlay.BgPool.DropTribe" : folded ? "Overlay.BgPool.AddTribe" : "Overlay.BgPool.OnlyTribe", title),
        };
    }

    private void RebuildTiers()
    {
        if (_bg is not { } bg)
        {
            return;
        }

        // Tier 7 stays in the row while the pool has its minions; a lobby that does not reach it shows it faded.
        var max = BgMinionPins.LibraryTiers(bg.MaxTechLevel, _cards.BattlegroundsMinions);
        var shown = _tiers.Count;
        // Runs on every Battlegrounds snapshot: only a tab whose state moved is replaced.
        Sync(ref _tiers, nameof(Tiers), Enumerable.Range(1, max)
            .Select(t => Tab(t, current: t == bg.TechLevel, selected: SelectedTiers.Contains(t), locked: t > Math.Max(6, bg.MaxTechLevel)))
            .ToList());
        if (_tiers.Count != shown)
        {
            Raise(nameof(LibraryShield));
        }

        static TierButton Tab(int tier, bool current, bool selected, bool locked) => new(tier, current, selected, locked)
        {
            Name = Loc.F("Overlay.Browser.Title", tier),
            Tip = locked ? Loc.F("Overlay.BgPool.LockedTier", tier) : current ? Loc.F("Overlay.BgPool.YourTier", tier) : string.Empty,
        };
    }

    private void RebuildBrowser()
    {
        if (_bg is not { } bg || SelectedTiers.Count == 0)
        {
            ShowBrowser([]);
            PoolEmptyText = string.Empty;
            return;
        }

        _fingerprints["BrowserRaces"] = string.Join(',', bg.Races);
        var lobby = bg.Races.ToHashSet(StringComparer.Ordinal);
        var inLobby = _cards.BattlegroundsMinions
            .Where(c => (bg.IsDuos || !c.IsBattlegroundsDuosExclusive))
            .Where(c => lobby.Count == 0 || c.Races.Count == 0 || c.Races.Any(r => r == "ALL" || lobby.Contains(r)))
            .ToList();
        var tiers = SelectedTiers;
        var minions = inLobby
            .Where(c => tiers.Contains(c.TechLevel))
            .Where(c => InChosenTribe(c.Races))
            .ToList();

        var groups = new List<(BrowserHead Head, IReadOnlyList<BrowserCard> Cards)>();
        // The pinned minions this lobby can offer, whatever the tier and tribe on show, in the order they were pinned.
        var pinned = _pinnedMinions
            .Select(id => inLobby.Find(c => c.Id == id))
            .OfType<Card>()
            .Select(Minion)
            .ToList();
        if (pinned.Count > 0)
        {
            groups.Add((new BrowserHead(Loc.T("Overlay.BgPool.Pinned"), string.Empty, Pinned: true, pinned.Count), pinned));
        }

        // Before the lobby is known, show every tribe in the pool; with tribes chosen, the cards of those only, and a minion
        // of two tribes goes under the first chosen one.
        var order = lobby.Count > 0
            ? bg.Races.ToList()
            : minions.SelectMany(c => c.Races).Where(r => r != "ALL").Distinct().Order(StringComparer.Ordinal).ToList();
        var known = order.Where(r => SelectedTribes.Count == 0 || SelectedTribes.Contains(r)).ToHashSet(StringComparer.Ordinal);
        var tierGroups = 0;
        foreach (var race in order.Append("ALL").Append(string.Empty))
        {
            var filters = lobby.Contains(race);
            if (filters && !known.Contains(race))
            {
                var left = inLobby.Count(c => tiers.Contains(c.TechLevel) && c.Races.Contains(race) && !c.Races.Contains("ALL"));
                if (left > 0)
                {
                    groups.Add((FilterHead(race, left), []));
                }

                continue;
            }

            var cards = minions
                .Where(c => race.Length == 0 ? c.Races.Count == 0 : race == "ALL" ? c.Races.Contains("ALL") : c.Races.Contains(race) && !c.Races.Contains("ALL"))
                .Where(c => race.Length == 0 || race == "ALL" || c.Races.First(known.Contains) == race)
                .OrderBy(c => c.TechLevel)
                .ThenBy(c => c.Name, StringComparer.CurrentCulture)
                .Select(Minion)
                .ToList();
            // A chosen tribe keeps its head without cards too: the click that takes it off.
            if (cards.Count > 0 || (filters && SelectedTribes.Count > 0))
            {
                groups.Add((filters ? FilterHead(race, cards.Count) : new BrowserHead(TitleOf(race), race, Pinned: false, cards.Count), cards));
                tierGroups += cards.Count > 0 ? 1 : 0;
            }
        }

        // With tribes chosen the list shows their minions only; tavern spells belong to no tribe.
        var spells = _cards.BattlegroundsSpells.Where(c => tiers.Contains(c.TechLevel) && SelectedTribes.Count == 0)
            .OrderBy(c => c.TechLevel).ThenBy(c => c.Name, StringComparer.CurrentCulture)
            .Select(c => new BrowserCard(c.Id, c.Name) { Tier = c.TechLevel }).ToList();
        if (spells.Count > 0)
        {
            groups.Add((new BrowserHead(Loc.T("Overlay.Browser.TavernSpells"), string.Empty, Pinned: false, spells.Count), spells));
            tierGroups++;
        }

        ShowBrowser(groups);
        PoolEmptyText = tierGroups == 0 && SelectedTribes.Count > 0 ? Loc.T("Overlay.BgPool.EmptyChoice") : string.Empty;

        string TitleOf(string race) => race.Length == 0 ? Loc.T("Overlay.Browser.Neutral") : race == "ALL" ? Loc.T("Overlay.Browser.AllTribes") : ToTribeIcon(race).Plural;
    }

    private BrowserCard Minion(Card card)
    {
        var pinned = _pinnedMinions.Contains(card.Id, StringComparer.Ordinal);
        return new BrowserCard(card.Id, card.Name)
        {
            CanPin = true,
            Pinned = pinned,
            Tier = card.TechLevel,
            PinTip = Loc.F(pinned ? "Overlay.BgPool.Unpin" : "Overlay.BgPool.Pin", card.Name),
        };
    }
}
