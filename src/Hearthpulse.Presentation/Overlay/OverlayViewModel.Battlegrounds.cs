using System.Globalization;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Api;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

public sealed partial class OverlayViewModel
{
    private void UpdateBattlegrounds(BattlegroundsView view)
    {
        Turn = view.Turn;
        IsDuos = view.IsDuos;
        Phase = view.IsHeroSelection ? Loc.T("Overlay.Phase.HeroSelection") : view.InCombat ? Loc.T("Overlay.Phase.Combat") : Loc.T("Overlay.Phase.Recruit");
        Replace(nameof(Tribes), view.Races, r => r, () =>
        {
            Tribes = view.Races.Select(r => Races.Display(r, _locale)).ToList();
            RebuildTribeChips();
        });
        UpdateOdds(view);
        RebuildTiers();

        // Only "Mark the best" singles an option out; "Stats only" keeps the advisor's numbers but every flag false.
        var highlight = ShowBestBadges;

        // Lobby-adjusted numbers only mean something once the tribes are known.
        var lobbyKnown = view.Races.Count >= 4;
        var heroTierTip = Loc.T("Overlay.Tier.Heroes");
        // A medal holds the letter and the number only; the rest is its tooltip.
        Replace(nameof(HeroPicks), view.HeroOptions, h => $"{heroTierTip}{lobbyKnown}{h.CardId}{h.Meta}{h.Stats}{highlight && h.Recommended}{string.Join(',', h.TopComps ?? [])}", () => HeroPicks = !view.HeroOptions.Any(h => h.Meta is not null) ? [] : view.HeroOptions
            .Select(h => new HeroPickCard(
                h.CardId,
                h.Name,
                h.Meta?.Tier ?? string.Empty,
                h.Meta is null ? string.Empty : (lobbyKnown ? h.Meta.AdjustedPosition : h.Meta.AveragePosition).ToString("0.00", CultureInfo.CurrentCulture),
                highlight && h.Recommended)
            {
                TierTip = HeroTip(h, lobbyKnown, heroTierTip),
            })
            .ToList());

        var trinketTierTip = Loc.T("Overlay.Tier.Heroes");
        var trinketsLate = _dataHealth.Section(DataSection.BgTrinkets).Delayed;
        Replace(nameof(TrinketPicks), view.TrinketOptions, t => $"{trinketTierTip}{t.CardId}{t.Meta}{highlight && t.Recommended}{trinketsLate}", () =>
        {
            TrinketPicks = !view.TrinketOptions.Any(t => t.Meta is not null) ? [] : view.TrinketOptions
                .Select(t => new TrinketBadge(
                    t.CardId,
                    t.Name,
                    t.Meta?.Tier ?? string.Empty,
                    t.Meta?.AveragePlacement.ToString("0.00", CultureInfo.CurrentCulture) ?? string.Empty,
                    highlight && t.Recommended)
                {
                    TierTip = t.Meta is null
                        ? trinketTierTip
                        : string.Join("\n", trinketTierTip, Loc.F("Overlay.Badge.PickRate", t.Meta.PickRate.ToString("P0", CultureInfo.CurrentCulture)), TrinketSource(t.Meta)),
                })
                .ToList();
            // Under the row, and only while the data API's collector of these numbers is late: fresh numbers need no date
            // (it is in the tooltip, with the source).
            BgTrinketDataNote = view.TrinketOptions.Select(t => t.Meta).FirstOrDefault(m => m is { External: true }) is { } meta
                ? DataHealthText.Overlay(meta.Updated, _dataHealth, DataSection.BgTrinkets)
                : string.Empty;
        });

        var mode = $"{_pickHints}";

        // One slot per option in screen order, so each medal lands above its own card. The Timewarped tavern's options
        // lie on the tavern's own spots: their letters are in the tavern row (UpdateBgShop), none here.
        var timewarp = TimewarpOffered(view);
        Replace(nameof(DiscoverBadges), view.DiscoverAdvice, d => $"{mode}{timewarp}{d.Slot}{d.Best}{d.Placement:0.000}", () =>
        {
            DiscoverBadges = timewarp ? [] : view.DiscoverAdvice
                .OrderBy(d => d.Slot)
                .Select(d => new DiscoverBadge(
                    d.Placement is { } place ? BattlegroundsAdvisor.TierOf(place) : string.Empty,
                    d.Placement?.ToString("0.00", CultureInfo.CurrentCulture) ?? string.Empty,
                    highlight && d.Best))
                .ToList();
        });
        UsageNote = view.UsageNote ?? string.Empty;

        // "Mark the best" badges the best buy and other strong ones; "Stats only" shows what is known about every minion.
        UpdateBgShop(view, highlight, mode);

        if (SelectedTiers.Count > 0 && _fingerprints.GetValueOrDefault("BrowserRaces") != string.Join(',', view.Races))
        {
            RebuildBrowser();
        }
    }

    /// <summary>
    /// The tooltip of a hero's comps: one block per comp - name, the source's tier letter and difficulty, then its
    /// advice. Empty without comps.
    /// </summary>
    private static string CompsTip(IReadOnlyList<BgHeroComp>? comps) =>
        comps is not { Count: > 0 }
            ? string.Empty
            : Loc.T("Overlay.Hero.CompsTitle") + "\n" + string.Join('\n', comps.Take(2).Select(c =>
            {
                var facts = new[]
                {
                    c.Tier.Length > 0 ? Loc.F("Overlay.Hero.CompTier", c.Tier) : string.Empty,
                    c.Difficulty switch
                    {
                        "easy" => Loc.T("Main.Bg.CompDifficulty.Easy"),
                        "medium" => Loc.T("Main.Bg.CompDifficulty.Medium"),
                        "hard" => Loc.T("Main.Bg.CompDifficulty.Hard"),
                        _ => c.Difficulty,
                    },
                }.Where(f => f.Length > 0).ToList();
                return "\n" + c.Name + (facts.Count > 0 ? " · " + string.Join(" · ", facts) : string.Empty)
                    + (c.Tip is { Length: > 0 } tip ? "\n" + tip : string.Empty);
            }));

    /// <summary>
    /// The hero medal's tooltip (design section 2), a block each: the place in words (in this lobby and overall once
    /// four tribes are known) with the player's own results; the comps the lobby allows; what the tier letters mean,
    /// how often players pick the hero (which says nothing of its strength) and where the numbers come from.
    /// </summary>
    private static string HeroTip(BgHeroOption hero, bool lobbyKnown, string tiers)
    {
        var meta = hero.Meta;
        static string Number(double value) => value.ToString("0.00", CultureInfo.CurrentCulture);
        var place = meta is null
            ? string.Empty
            : lobbyKnown
                ? Loc.F("Overlay.BgPicks.PlaceTip", meta.Tier, Number(meta.AdjustedPosition), Number(meta.AveragePosition))
                : Loc.F("Overlay.BgPicks.PlaceTipPlain", meta.Tier, Number(meta.AveragePosition));
        var personal = hero.Stats is { Games: > 0 } s ? Loc.P("Overlay.Hero.Personal", s.Games, s.AveragePlace) : string.Empty;
        var scale = meta is null
            ? tiers
            : string.Join('\n', tiers, Loc.F("Overlay.Badge.PickRate", meta.PickRate.ToString("P0", CultureInfo.CurrentCulture)),
                Loc.T("Overlay.Source.External") + (meta.DataPoints > 0 ? " · " + Loc.P("Overlay.Source.Games", meta.DataPoints) : string.Empty));
        return string.Join("\n\n", new[] { string.Join('\n', new[] { place, personal }.Where(l => l.Length > 0)), CompsTip(hero.TopComps), scale }
            .Where(b => b.Length > 0));
    }

    /// <summary>
    /// Where a trinket's numbers come from: the source by its name (Hearthpulse data, or the stats pool for our own),
    /// its date, and the sample - a lower bound is said to be one, never shown as a count of games.
    /// </summary>
    private static string TrinketSource(TrinketMeta meta)
    {
        var parts = new List<string> { meta.External ? Loc.T("Overlay.Source.External") : Loc.T("Overlay.Source.Pool") };
        if (meta.Updated is { } at)
        {
            parts.Add(Loc.F("Overlay.Source.Updated", at.ToLocalTime()));
        }

        if (meta.DataPoints > 0)
        {
            parts.Add(Loc.P(meta.GamesAreMinimum ? "Overlay.Source.GamesAtLeast" : "Overlay.Source.Games", meta.DataPoints));
        }

        return string.Join(" · ", parts);
    }

    private void UpdateLobbyAndSession(BattlegroundsView view, LiveSnapshot snapshot)
    {
        var rows = view.Opponents
            .Select(o => WithMainTribe(new LobbyRow(
                o.Place,
                o.HeroCardId,
                o.HeroName,
                o.Health + o.Armor,
                o.TechLevel,
                o.Triples,
                // The player's last fight with them, from the player's side: what the player dealt or took.
                o.LastResult switch { "Win" => Loc.F("Overlay.Lobby.Won", o.LastDamage), "Loss" => Loc.F("Overlay.Lobby.Lost", o.LastDamage), "Tie" => Loc.T("Overlay.Lobby.Tie"), _ => string.Empty },
                o.LastResult ?? string.Empty,
                o.IsNextOpponent,
                o.Dead,
                false), o.LastBoard, view.Races))
            .ToList();
        if (view.HeroCardId is { } hero)
        {
            rows.Add(WithMainTribe(new LobbyRow(view.Place, hero, _cards.NameOf(hero), view.Health + view.Armor, view.TechLevel, view.Triples,
                string.Empty, string.Empty, false, view.Health <= 0, true), view.Board, view.Races));
        }

        // In place: a fight changes one or two rows, and the others keep their portraits.
        Replace(nameof(LobbyRows), rows, r => $"{r.Place}{r.HeroCardId}{r.Health}{r.Tier}{r.Triples}{r.Last}{r.Next}{r.Dead}{r.Tribe?.Key}{r.Tribe?.Plural}{r.TribeCount}{r.BoardCount}", () => Sync(ref _lobbyRows, nameof(LobbyRows), rows
            .OrderBy(r => Places.SortKey(r.Place))
            .ToList()));

        UpdateSession(view, snapshot);
    }

    // Tavern row geometry in 1080-unit overlay space (HDT: minion 0.12H plus a 0.0039H margin each side).
    public const double ShopRowWidth = 7 * ShopMinionPitch;

    /// <summary>The step between two cards of the tavern row: a capsule, a ring or a medal is centred in a slot this wide.</summary>
    public const double ShopMinionPitch = 138;
    private const double ShopRowCenter = ShopRowWidth / 2;
    private const int StrongPick = 40;
}
