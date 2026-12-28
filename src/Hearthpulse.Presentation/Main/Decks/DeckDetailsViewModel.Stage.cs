using System.Globalization;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Main.Home;
using Hearthpulse.App.Main.Stats;
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Main.Stats;
using Hearthpulse.UI.Overlay;
#endif
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Decks;
#else
namespace Hearthpulse.UI.Main.Decks;
#endif

/// <summary>The head of the deck page: the deck on the stage and the figures under it. Both follow the matchup filter.</summary>
public sealed partial class DeckDetailsViewModel
{
    private IReadOnlyList<HomeFigure> _figures = [];

    /// <summary>The deck on the stage: the cards it is known by, its win rate where a game has its place, its name and record.</summary>
    public StageViewModel Stage { get; }

    /// <summary>The length of a game, the win rate against the meta archetype, going first and on the coin; without what the games do not tell.</summary>
    public IReadOnlyList<HomeFigure> Figures { get => _figures; private set => Set(ref _figures, value); }

    private static HomeStage StageOf(DeckFamily family, DeckSummary summary, string? archetype, string format, CardDb cards)
    {
        // The class unless the name starts with it, the format, the versions, the meta archetype; under them the last game.
        var className = OverlayViewModel.ClassName(family.PlayerClass);
        var facts = string.Join(", ", new[]
        {
            RowText.NameHasClass(family.Name, className) ? null : className,
            format,
            family.Versions.Count > 1 ? Loc.P("Deck.VersionCount", family.Versions.Count) : null,
            archetype,
        }.Where(s => !string.IsNullOrEmpty(s)));
        var record = summary.Record;
        var known = HomeTable.KnownBy(family.Main.Cards.Select(c => cards.Get(c.Key)).OfType<Card>());
        return new HomeStage(
            family.Key,
            Percent(record.WinRate),
            IsPlace: true,
            record.Games < DeckDetails.SmallSample ? "Few" : MetaTiers.WinRateSign(record.WinRate ?? 0) switch { > 0 => "Win", < 0 => "Loss", _ => "Even" },
            MainViewModel.ClassHero(family.PlayerClass),
            family.Name,
            facts + "\n" + Loc.F("Deck.LastPlayed", MainViewModel.When(family.LastPlayed)),
            record.Games == 0 ? Loc.T("Deck.WinRate.NoGames") : $"{Loc.P("Stats.Games", record.Games)}, {record.Wins}–{record.Losses}",
            string.Empty,
            0,
            new HomeTable([], known, string.Empty, known.Count > 0 ? string.Empty : Loc.T("Stats.Ct.NoCardList")),
            Replay: null)
        {
            IsDeck = true,
            CanOpen = false,
        };
    }

    /// <param name="summary">The games shown.</param>
    /// <param name="all">How many games the deck has when only some are shown; null for all of them.</param>
    /// <param name="metaWinRate">The win rate of the meta archetype the list fits; null without one.</param>
    private static IEnumerable<HomeFigure> FiguresOf(DeckSummary summary, int? all, double? metaWinRate)
    {
        if (all is { } count)
        {
            yield return new HomeFigure(summary.Record.Games.ToString("N0", CultureInfo.CurrentCulture), Loc.F("Deck.Tile.GamesOf", count), string.Empty);
        }

        if (CtOverview.LengthOf(summary.AverageTurns, summary.AverageDuration) is { } length)
        {
            yield return length;
        }

        if (metaWinRate is { } meta && summary.Record.WinRate is { } rate)
        {
            yield return new HomeFigure(Signed((rate - meta) * 100), Loc.T("Deck.Figure.VsMeta"), Loc.F("Deck.Figure.Meta", Percent(meta)));
        }

        foreach (var turn in CtOverview.TurnsOf(summary.OnPlay, summary.OnCoin))
        {
            yield return turn;
        }
    }
}
