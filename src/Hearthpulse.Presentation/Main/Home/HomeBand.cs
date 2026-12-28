using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Home;
#else
namespace Hearthpulse.UI.Main.Home;
#endif

/// <summary>A figure of Home's band: the number and two short lines of what it counts.</summary>
public sealed record HomeFigure(string Value, string Line1, string Line2) : IImmutableView
{
    public string Spoken => $"{Value}, {Line1} {Line2}";
}

/// <summary>
/// The band under Home's stage: the rating with its line (the last ranked game's rank for a player without
/// Battlegrounds), and at most two figures of the last days.
/// </summary>
/// <param name="Main">Null when neither a rating nor a rank was read.</param>
/// <param name="Note">Why there is no rating, or why it stands still; empty when there is nothing to explain.</param>
/// <param name="Points">The rating game by game, oldest first; under two points no line is drawn.</param>
public sealed record HomeBand(HomeFigure? Main, string Note, IReadOnlyList<double> Points, IReadOnlyList<HomeFigure> Figures) : IImmutableView
{
    /// <summary>The games the rating's line is read for.</summary>
    public const int RatingGames = 200;

    public bool HasLine => Points.Count >= 2;

    /// <param name="recent">The games newest first.</param>
    /// <param name="rating">The rating of <paramref name="duos"/>'s mode, oldest first.</param>
    /// <param name="duos">The rating is the Duos one.</param>
    /// <param name="now">The rating as Hearthstone reports it; empty before it does.</param>
    /// <param name="note">Why the client is not read; empty while it is.</param>
    /// <param name="today">The local day it is.</param>
    public static HomeBand Of(IReadOnlyList<GameRecord> recent, IReadOnlyList<RatingPoint> rating, bool duos, string now, string note, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(recent);
        ArgumentNullException.ThrowIfNull(rating);
        var played = recent.Where(g => !g.IsAbandoned).ToList();
        var figures = FiguresOf(played, duos, today);
        var value = now.Length > 0 ? now : rating.Count > 0 ? rating[^1].Rating.ToString("N0", CultureInfo.CurrentCulture) : string.Empty;
        if (value.Length > 0)
        {
            // From the rating before the first game, as the Battlegrounds page counts it (BgSummary.NetRating)
            var change = rating.Count >= 2 ? rating[^1].Rating - (rating[0].Before is > 0 and var before ? before : rating[0].Rating) : 0;
            return new HomeBand(
                new HomeFigure(value, Loc.T(duos ? "Main.Home.Band.Duos" : "Main.Home.Band.Solo"),
                    rating.Count < 2 ? string.Empty
                    : rating.Count < RatingGames ? Loc.F("Main.Home.Band.AllTime", change)
                    : Loc.F("Main.Home.Band.LastGames", change, RatingGames)),
                note,
                rating.Select(p => (double)p.Rating).ToList(),
                figures);
        }

        // A Battlegrounds player is told why there is no rating; one whose last game was another shows the ladder's rank.
        var rank = RankInfo.Localize(played.Find(g => g.Mode == "Ranked" && g.Rank is { Length: > 0 })?.Rank);
        return played.Exists(g => g.IsBattlegrounds) && (string.IsNullOrEmpty(rank) || played[0].IsBattlegrounds)
            ? new HomeBand(null, note.Length > 0 ? note : Loc.T("Main.Home.Band.NoRating"), [], figures)
            : new HomeBand(string.IsNullOrEmpty(rank) ? null : new HomeFigure(rank, Loc.T("Main.Home.Band.Rank"), Loc.T("Main.Home.Band.RankLast")),
                string.Empty, [], figures);
    }

    /// <summary>
    /// The last week's figures, the last month's for a player back from a break: the average place, then the top half in
    /// Battlegrounds or the win rate of the other games.
    /// </summary>
    private static IReadOnlyList<HomeFigure> FiguresOf(List<GameRecord> played, bool duos, DateTime today)
    {
        foreach (var (days, key) in new[] { (7, "Main.Home.Band.Week"), (30, "Main.Home.Band.Month") })
        {
            var since = today.AddDays(1 - days);
            var games = played.Where(g => g.StartedAt >= since).ToList();
            var figures = FiguresIn(games, duos, Loc.T(key));
            if (figures.Count > 0)
            {
                return figures;
            }
        }

        return [];
    }

    private static List<HomeFigure> FiguresIn(List<GameRecord> games, bool duos, string period)
    {
        var figures = new List<HomeFigure>(2);
        // Solo and Duos places do not mix (2nd of four is not 2nd of eight): those of the rating's mode.
        var places = games.Where(g => g.Mode == (duos ? "Duos" : "Battlegrounds") && g.Placement > 0).ToList();
        if (places.Count > 0)
        {
            figures.Add(new HomeFigure(places.Average(g => g.Placement).ToString("0.0", CultureInfo.CurrentCulture),
                Loc.T(duos ? "Main.Home.Band.AvgPlaceDuos" : "Main.Home.Band.AvgPlace"), period));
        }

        var decided = games.Where(g => !g.IsBattlegrounds && g.Result is "Win" or "Loss").ToList();
        if (decided.Count > 0)
        {
            var wins = decided.Count(g => g.Result == "Win");
            figures.Add(new HomeFigure(((double)wins / decided.Count).ToString("P0", CultureInfo.CurrentCulture),
                Loc.F("Main.Home.Band.WinRate", $"{wins}–{decided.Count - wins}"), period));
        }
        else if (places.Count > 0)
        {
            var top = duos ? 2 : 4;
            figures.Add(new HomeFigure(((double)places.Count(g => g.Placement <= top) / places.Count).ToString("P0", CultureInfo.CurrentCulture),
                Loc.F("Main.Home.Band.Top", top), Loc.F("Main.Home.Band.OfGames", places.Count)));
        }

        return figures;
    }
}
