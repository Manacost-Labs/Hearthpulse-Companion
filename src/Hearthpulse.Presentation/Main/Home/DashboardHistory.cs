using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Home;
#else
namespace Hearthpulse.UI.Main.Home;
#endif

/// <summary>Only the recent games, visible card details and rating series used by Home and the library.</summary>
internal sealed record DashboardHistory(
    IReadOnlyList<GameRecord> Recent,
    HomeGames Home,
    int Total,
    IReadOnlyList<RatingPoint> Rating,
    (string Mode, IReadOnlyList<RatingPoint> Points) HomeRating,
    bool HasBgGames)
{
    public static DashboardHistory Read(HistoryStore history, CardDb cards, string mode, CancellationToken token)
    {
        var recent = history.Recent(400, cancellationToken: token);
        var homeMode = recent.FirstOrDefault(g => g.IsBattlegrounds)?.Mode ?? "Battlegrounds";
        token.ThrowIfCancellationRequested();
        var rating = history.RatingHistory(mode, HomeBand.RatingGames);
        var shown = history.WithCards(recent.Take(HomeGames.Shown).ToArray(), static g => !g.IsBattlegrounds);
        var home = HomeGames.Of(recent, shown, cards, DateTime.Today);
        token.ThrowIfCancellationRequested();
        return new DashboardHistory(recent, home, history.GameCount(), rating,
            (homeMode, homeMode == mode ? rating : history.RatingHistory(homeMode, HomeBand.RatingGames)),
            rating.Count >= 2 || history.HasPlacement(mode));
    }
}
