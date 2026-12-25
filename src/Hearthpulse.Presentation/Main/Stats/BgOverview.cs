using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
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

/// <summary>The Battlegrounds page's figures over the games of the chosen mode and period.</summary>
/// <param name="Played">"51 games, 19 h 26 min"; empty without games.</param>
/// <param name="PlayedTip">How long a game took on average.</param>
/// <param name="Rating">The rating after the last of the games, its record and what the games changed; null when none was read.</param>
/// <param name="Place">The average place and the share of the top half; null without games.</param>
public sealed record BgOverview(string Played, string PlayedTip, HomeFigure? Rating, HomeFigure? Place) : IImmutableView
{
    public static BgOverview None { get; } = new(string.Empty, string.Empty, null, null);

    /// <param name="summary">The games' sums.</param>
    /// <param name="games">The games themselves, for the length of one.</param>
    /// <param name="rating">The rating after the last game; null when none was read.</param>
    /// <param name="duos">Duos: four places, the top half is two.</param>
    /// <param name="period">The chosen period, named beside what the rating changed.</param>
    public static BgOverview Of(BgSummary summary, IReadOnlyList<GameRecord> games, int? rating, bool duos, StatsPeriod period)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(games);
        if (summary.Games == 0)
        {
            return None;
        }

        var timed = games.Count(g => g.Duration > TimeSpan.Zero);
        var played = Loc.P("Stats.Games", summary.Games);
        return new BgOverview(
            timed > 0 ? $"{played}, {MainViewModel.Hours(summary.TimePlayed)}" : played,
            timed > 0 ? Loc.F("Stats.Bg.MinPerGame", summary.TimePlayed.TotalMinutes / timed) : string.Empty,
            rating is { } now ? new HomeFigure(now.ToString("N0", CultureInfo.CurrentCulture), RatingLine(now, summary.HighestRating ?? now, period), Change(summary.NetRating, period)) : null,
            summary.AveragePlacement is { } place ? new HomeFigure(place.ToString("0.00", CultureInfo.CurrentCulture), Loc.T("Main.Home.Band.AvgPlace"), TopHalf(summary.PlacementCounts, duos)) : null);
    }

    /// <summary>"rating, a record": over all games a record, in a period only its highest.</summary>
    private static string RatingLine(int now, int highest, StatsPeriod period) =>
        period == StatsPeriod.All
            ? now >= highest ? Loc.T("Stats.Bg.RatingRecord") : Loc.F("Stats.Bg.RatingWithRecord", highest)
            : now >= highest ? Loc.T("Stats.Bg.Rating") : Loc.F("Stats.Bg.RatingWithHighest", highest);

    private static string Change(int? net, StatsPeriod period) => net is not { } change ? string.Empty : Loc.F(
        period switch
        {
            StatsPeriod.Week => "Stats.Bg.ChangeWeek",
            StatsPeriod.Month => "Stats.Bg.ChangeMonth",
            StatsPeriod.Season => "Stats.Bg.ChangeThisMonth",
            _ => "Main.Home.Band.AllTime",
        },
        change);

    private static string TopHalf(IReadOnlyList<int> counts, bool duos)
    {
        var top = duos ? 2 : 4;
        return Loc.F("Stats.Bg.TopHalf", counts.Take(top).Sum() / (double)Math.Max(1, counts.Sum()), top);
    }
}

/// <summary>A game on its place's lane: its hero, and the game in words for the hover plate and a screen reader.</summary>
public sealed record BgPlaceGame(string Key, string HeroCardId, string Tip, string Spoken) : IImmutableView
{
    /// <summary>More than any window has room for on one lane.</summary>
    public const int Kept = 60;

    internal static BgPlaceGame Of(GameRecord game, CardDb cards)
    {
        var name = cards.NameOf(MainViewModel.HeroOf(game));
        var facts = $"{MainViewModel.Ordinal(game.Placement)}, {MainViewModel.When(game.StartedAt)}{(game.RatingDelta is { } change ? $", {MainViewModel.ChangeText(change)}" : string.Empty)}";
        return new BgPlaceGame(game.Key, MainViewModel.HeroOf(game), $"{name}\n{facts}", $"{name}, {facts}");
    }
}
