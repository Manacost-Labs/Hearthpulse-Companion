using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Stats;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Overlay;
#endif

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Home;
#else
namespace Hearthpulse.UI.Main.Home;
#endif

/// <summary>A saved game in words, the same on Home and in History: its name, its facts, its day.</summary>
internal static class GameWords
{
    /// <summary>A Battlegrounds game is its hero's; another one its deck's, else its class's. An Arena deck has no name of its own ("Deck").</summary>
    public static string NameOf(GameRecord game, CardDb cards) =>
        game.IsBattlegrounds ? cards.NameOf(MainViewModel.HeroOf(game))
        : game.Mode != "Arena" && game.DeckName is { Length: > 0 } deck ? DeckName.Display(deck)
        : game.PlayerClass.Length > 0 ? OverlayViewModel.ClassName(game.PlayerClass)
        : MainViewModel.ModeOf(game);

    /// <summary>The mode (not for solo Battlegrounds, which the board and the place already say), the opponent, the rank, the turns.</summary>
    public static IEnumerable<string> FactsOf(GameRecord game, bool withRank)
    {
        if (game.Mode != "Battlegrounds")
        {
            yield return MainViewModel.ModeOf(game);
        }

        if (!game.IsBattlegrounds && game.OpponentClass.Length > 0)
        {
            yield return Loc.F("Main.Game.Vs", OverlayViewModel.ClassName(game.OpponentClass));
        }

        // An Arena record keeps the ladder rank of the day: not this game's.
        if (withRank && game.Mode == "Ranked" && RankInfo.Localize(game.Rank) is { Length: > 0 } rank)
        {
            yield return rank;
        }

        if (game.Turns > 0)
        {
            yield return Loc.P("Main.Game.Turns", game.Turns);
        }
    }

    /// <summary>The length ("15 мин"), when the times are ones a game can have.</summary>
    public static IEnumerable<string> LengthOf(GameRecord game) =>
        (int)Math.Round((game.EndedAt - game.StartedAt).TotalMinutes) is > 0 and < 600 and var minutes ? [Loc.F("Library.Minutes", minutes)] : [];

    /// <summary>Each fact stays on one line when the caption wraps.</summary>
    public static string Join(IEnumerable<string> facts) => string.Join(", ", facts.Select(MainViewModel.Unbroken));

    public static int PlaceOf(GameRecord game) => game is { IsBattlegrounds: true, IsAbandoned: false } ? Math.Max(0, game.Placement) : 0;

    /// <summary>Win or Loss (a Battlegrounds place in the top half wins), else the record's own result.</summary>
    public static string ResultKeyOf(GameRecord game) =>
        PlaceOf(game) is > 0 and var place ? place <= (game.Mode == "Duos" ? 2 : 4) ? "Win" : "Loss" : game.Result;

    public static string DayTitle(DateTime day, DateTime today) =>
        day == today ? Loc.T("Main.Home.Day.Today")
        : day == today.AddDays(-1) ? Loc.T("Main.Home.Day.Yesterday")
        : day.ToString(Loc.T(day.Year == today.Year ? "Main.Home.Day.Format" : "Main.Home.Day.FormatYear"), Loc.DateCulture);

    /// <summary>"4 игры, 2–1, среднее место 4,5": the wins and losses of the games without places, the average of the ones with.</summary>
    public static string DaySummary(IReadOnlyCollection<GameRecord> games)
    {
        var parts = new List<string> { Loc.P("Stats.Games", games.Count) };
        var wins = games.Count(g => !g.IsBattlegrounds && g.Result == "Win");
        var losses = games.Count(g => !g.IsBattlegrounds && g.Result == "Loss");
        if (wins + losses > 0)
        {
            parts.Add($"{wins}–{losses}");
        }

        var places = games.Select(PlaceOf).Where(p => p > 0).ToList();
        if (places.Count > 0)
        {
            parts.Add(Loc.F("Main.Home.Day.AvgPlace", places.Average()));
        }

        return string.Join(", ", parts);
    }

    public static DateTime Local(DateTime at) => at.Kind == DateTimeKind.Utc ? at.ToLocalTime() : at;
}
