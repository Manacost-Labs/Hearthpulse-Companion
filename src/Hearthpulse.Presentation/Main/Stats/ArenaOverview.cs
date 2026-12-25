using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Main.Home;
#else
using Hearthpulse.UI.Main.Home;
#endif

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>The Arena page's figures over the runs of the chosen Arena and period.</summary>
/// <param name="Played">"26 games, 4 h 12 min"; empty without runs.</param>
/// <param name="Figures">The runs, the wins of a run, the win rate and the rewards; without what the runs do not tell.</param>
public sealed record ArenaOverview(string Played, IReadOnlyList<HomeFigure> Figures) : IImmutableView
{
    public static ArenaOverview None { get; } = new(string.Empty, []);

    public static ArenaOverview Of(IReadOnlyList<ArenaRun> runs, IReadOnlyDictionary<string, ArenaRewards> rewards)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(rewards);
        if (runs.Count == 0)
        {
            return None;
        }

        var summary = ArenaStats.Summary(runs);
        var played = Loc.P("Stats.Games", summary.Record.Games);
        return new ArenaOverview(
            summary.TimePlayed > TimeSpan.Zero ? $"{played}, {MainViewModel.Hours(summary.TimePlayed)}" : played,
            [.. FiguresOf(runs, summary), .. RewardsOf(runs, rewards) is { } earned ? [earned] : Array.Empty<HomeFigure>()]);
    }

    /// <summary>The gold entered for the runs, the other rewards under it; null while no run has rewards.</summary>
    internal static HomeFigure? RewardsOf(IEnumerable<ArenaRun> runs, IReadOnlyDictionary<string, ArenaRewards> rewards)
    {
        var entered = runs.Select(r => rewards.GetValueOrDefault(r.Key)).OfType<ArenaRewards>().ToList();
        if (entered.Count == 0)
        {
            return null;
        }

        var sum = ArenaRewards.Sum(entered);
        return new HomeFigure(sum.Gold.ToString("N0", CultureInfo.CurrentCulture), Loc.T("Stats.Arena.FigureGold"), MainViewModel.RewardsText(sum, withGold: false));
    }

    private static IEnumerable<HomeFigure> FiguresOf(IReadOnlyList<ArenaRun> runs, ArenaSummary summary)
    {
        yield return new HomeFigure(summary.Runs.ToString("N0", CultureInfo.CurrentCulture), Loc.P("Stats.Arena.FigureRuns", summary.Runs), Loc.F("Stats.Arena.Finished", runs.Count(r => r.Finished)));
        if (summary.AverageWins is { } wins)
        {
            yield return new HomeFigure(wins.ToString("0.0", CultureInfo.CurrentCulture), Loc.T("Stats.Arena.FigureWins"), Loc.T("Stats.Arena.PerFinishedRun"));
        }

        if (summary.Record.WinRate is { } rate)
        {
            yield return new HomeFigure(rate.ToString("P0", CultureInfo.CurrentCulture), Loc.F("Main.Home.Band.WinRate", $"{summary.Record.Wins}–{summary.Record.Losses}"),
                summary.Record.Games < DeckDetails.SmallSample ? Loc.T("Deck.Versions.FewGames") : string.Empty);
        }
    }
}
