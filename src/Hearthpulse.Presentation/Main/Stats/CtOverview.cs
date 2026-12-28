using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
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

/// <summary>The Standard and Wild pages' figures over the games of the chosen period.</summary>
/// <param name="Played">"64 games, 9 h 12 min"; empty without games.</param>
/// <param name="Figures">The rank, the win rate, the streak and the length of a game; without what the games do not tell.</param>
/// <param name="Turns">The win rate going first and on the coin.</param>
public sealed record CtOverview(string Played, IReadOnlyList<HomeFigure> Figures, IReadOnlyList<HomeFigure> Turns) : IImmutableView
{
    /// <summary>One win is not a streak.</summary>
    private const int ShortestStreak = 2;

    public static CtOverview None { get; } = new(string.Empty, [], []);

    public static CtOverview Of(ConstructedSummary summary, IReadOnlyList<GameRecord> games)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(games);
        if (games.Count == 0)
        {
            return None;
        }

        var played = Loc.P("Stats.Games", games.Count);
        return new CtOverview(
            summary.TimePlayed > TimeSpan.Zero ? $"{played}, {MainViewModel.Hours(summary.TimePlayed)}" : played,
            [.. FiguresOf(summary, games)],
            [.. TurnsOf(summary.OnPlay, summary.OnCoin)]);
    }

    private static IEnumerable<HomeFigure> FiguresOf(ConstructedSummary summary, IReadOnlyList<GameRecord> games)
    {
        if (summary.LatestRank is { } rank)
        {
            yield return new HomeFigure(rank, Loc.T("Stats.Ct.FigureRank"), summary.BestRank is { } best ? Loc.F("Stats.Ct.BestRank", MainViewModel.Unbroken(best)) : string.Empty);
        }

        if (summary.Record.WinRate is { } rate)
        {
            yield return new HomeFigure(rate.ToString("P0", CultureInfo.CurrentCulture), Loc.F("Main.Home.Band.WinRate", RecordOf(summary.Record)),
                summary.Record.Games < DeckDetails.SmallSample ? Loc.T("Deck.Versions.FewGames") : string.Empty);
        }

        if (ConstructedStats.Streak(games) is (>= ShortestStreak and var streak, var result))
        {
            yield return new HomeFigure(streak.ToString(CultureInfo.CurrentCulture), Loc.P(result == "Win" ? "Stats.Ct.FigureWins" : "Stats.Ct.FigureLosses", streak), Loc.T("Stats.Ct.FigureInARow"));
        }

        if (LengthOf(summary.AverageTurns, summary.AverageDuration) is { } length)
        {
            yield return length;
        }
    }

    /// <summary>The average game in turns, with its minutes; null when no game tells its turns.</summary>
    internal static HomeFigure? LengthOf(double? turns, TimeSpan? duration) => turns is { } average
        ? new HomeFigure(average.ToString("0.0", CultureInfo.CurrentCulture), Loc.T("Stats.Ct.FigureTurns"),
            duration is { } length ? Loc.F("Stats.Ct.FigureLength", length.TotalMinutes) : string.Empty)
        : null;

    /// <summary>The win rate going first and on the coin.</summary>
    internal static IEnumerable<HomeFigure> TurnsOf(WinLoss onPlay, WinLoss onCoin)
    {
        if (onPlay.WinRate is { } first)
        {
            yield return new HomeFigure(first.ToString("P0", CultureInfo.CurrentCulture), Loc.T("Stats.Ct.FigureOnPlay"), RecordOf(onPlay));
        }

        if (onCoin.WinRate is { } coin)
        {
            yield return new HomeFigure(coin.ToString("P0", CultureInfo.CurrentCulture), Loc.T("Stats.Ct.FigureOnCoin"), RecordOf(onCoin));
        }
    }

    private static string RecordOf(WinLoss record) => $"{record.Wins}–{record.Losses}";
}
