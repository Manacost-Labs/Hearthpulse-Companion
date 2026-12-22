using System.Globalization;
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

/// <summary>
/// The last game on Home's stage: the place (or the result in words), the hero, the time and the length, the rating it
/// left and its table.
/// </summary>
/// <param name="Place">"2-е", or "Победа" for a game without places.</param>
/// <param name="IsPlace">A place, drawn large; a word is not.</param>
/// <param name="Rating">The rating after the game; empty when it was not read.</param>
/// <param name="Replay">The game's replay file; null without one.</param>
public sealed record HomeStage(string Key, string Place, bool IsPlace, string ResultKey, string HeroCardId, string Name, string Caption,
    string Rating, string RatingChange, int RatingValue, HomeTable Table, string? Replay) : IImmutableView
{
    /// <summary>Only a saved board makes a picture to share.</summary>
    public bool CanShare => Table.HasMinions;

    /// <summary>The words of a stage read from left to right, for a screen reader.</summary>
    public string Spoken => string.Join(", ", new[] { Place, Name, Caption, Rating, RatingChange }.Where(s => s.Length > 0));

    public string TableTitle => Table.TitleOf($"{Name}, {Place}");
}

/// <summary>A game of Home's list: its place, its hero and its table in one row.</summary>
/// <param name="Place">The place as a number; empty for a game without places, which shows <see cref="ResultGlyph"/>.</param>
/// <param name="Caption">The turns and the length ("9 ходов, 15 мин"); <paramref name="CaptionNarrow"/> has the time in it.</param>
public sealed record HomeGameRow(string Key, string Place, string Result, string ResultKey, string HeroCardId, string Name, string Caption,
    string CaptionNarrow, string Time, string RatingChange, int RatingValue, HomeTable Table) : IImmutableView
{
    /// <summary>A check for a win, a cross for a loss, a dash for anything else.</summary>
    public string ResultGlyph => Place.Length > 0 ? string.Empty : ResultKey switch { "Win" => "\U000F012C", "Loss" => "\U000F0156", _ => "\U000F0374" };

    public bool Won => ResultKey == "Win";

    public bool Lost => ResultKey == "Loss";

    /// <summary>The row in words. Its table has its own (<see cref="TableTitle"/>); a table that was not saved is said here.</summary>
    public string Spoken => string.Join(", ", new[] { Name, Result, Caption, Time, RatingChange, Table.Missing }.Where(s => s.Length > 0));

    /// <summary>The time tells two games of one hero apart.</summary>
    public string TableTitle => Table.TitleOf($"{Name}, {Result}, {Time}");
}

/// <summary>The games of one day: its name and how it went, over every game of the day and not only the rows shown.</summary>
public sealed record HomeDay(string Title, string Summary, IReadOnlyList<HomeGameRow> Games) : IImmutableView;

/// <summary>Home's games as shown: the last one on the stage, the ones before it by day.</summary>
public sealed record HomeGames(HomeStage? Stage, IReadOnlyList<HomeDay> Days) : IImmutableView
{
    /// <summary>The games Home shows, the stage's included.</summary>
    public const int Shown = 8;

    public static HomeGames None { get; } = new(null, []);

    /// <param name="recent">The games newest first, for the days' figures.</param>
    /// <param name="shown">The first <see cref="Shown"/> of them with their card columns.</param>
    /// <param name="cards">The card data.</param>
    /// <param name="today">The local day it is.</param>
    public static HomeGames Of(IReadOnlyList<GameRecord> recent, IReadOnlyList<GameRecord> shown, CardDb cards, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(recent);
        ArgumentNullException.ThrowIfNull(shown);
        ArgumentNullException.ThrowIfNull(cards);
        if (shown.Count == 0)
        {
            return None;
        }

        var days = recent.ToLookup(g => Local(g.StartedAt).Date);
        return new HomeGames(
            StageOf(shown[0], cards, today),
            shown.Skip(1)
                .GroupBy(g => Local(g.StartedAt).Date)
                .Select(day => new HomeDay(DayTitle(day.Key, today), DaySummary(days[day.Key].ToList()), day.Select(g => RowOf(g, cards)).ToList()))
                .ToList());
    }

    private static HomeStage StageOf(GameRecord game, CardDb cards, DateTime today)
    {
        var at = Local(game.StartedAt);
        var time = at.ToString("HH:mm", CultureInfo.CurrentCulture);
        var when = at.Date == today ? Loc.F("Main.Home.Stage.Today", time)
            : at.Date == today.AddDays(-1) ? Loc.F("Main.Home.Stage.Yesterday", time)
            : Loc.F("Main.Home.Stage.Day", at.ToString("d MMMM", Loc.DateCulture), time);
        var place = PlaceOf(game);
        return new HomeStage(
            game.Key,
            place > 0 ? MainViewModel.Ordinal(place) : MainViewModel.ResultText(game.Result),
            place > 0,
            ResultKeyOf(game),
            MainViewModel.HeroOf(game),
            NameOf(game, cards),
            Join([when, .. FactsOf(game, withRank: true)]),
            game.RatingAfter is > 0 and var rating ? Loc.F("Main.Home.Stage.Rating", rating) : string.Empty,
            MainViewModel.ChangeText(game.RatingDelta),
            game.RatingDelta ?? 0,
            HomeTable.Of(game, cards),
            game.Replay);
    }

    private static HomeGameRow RowOf(GameRecord game, CardDb cards)
    {
        var place = PlaceOf(game);
        var time = Local(game.StartedAt).ToString("HH:mm", CultureInfo.CurrentCulture);
        var facts = FactsOf(game, withRank: false).ToList();
        var minutes = (int)Math.Round((game.EndedAt - game.StartedAt).TotalMinutes);
        return new HomeGameRow(
            game.Key,
            place > 0 ? place.ToString(CultureInfo.CurrentCulture) : string.Empty,
            place > 0 ? MainViewModel.Ordinal(place) : MainViewModel.ResultText(game.Result),
            ResultKeyOf(game),
            MainViewModel.HeroOf(game),
            NameOf(game, cards),
            Join(minutes is > 0 and < 600 ? [.. facts, Loc.F("Library.Minutes", minutes)] : facts),
            Join([.. facts, time]),
            time,
            MainViewModel.ChangeText(game.RatingDelta),
            game.RatingDelta ?? 0,
            HomeTable.Of(game, cards));
    }

    /// <summary>A Battlegrounds game is its hero's; another one its deck's, else its class's. An Arena deck has no name of its own ("Deck").</summary>
    private static string NameOf(GameRecord game, CardDb cards) =>
        game.IsBattlegrounds ? cards.NameOf(MainViewModel.HeroOf(game))
        : game.Mode != "Arena" && game.DeckName is { Length: > 0 } deck ? DeckName.Display(deck)
        : game.PlayerClass.Length > 0 ? OverlayViewModel.ClassName(game.PlayerClass)
        : MainViewModel.ModeOf(game);

    /// <summary>The mode (not for solo Battlegrounds, which the board and the place already say), the opponent, the rank, the turns.</summary>
    private static IEnumerable<string> FactsOf(GameRecord game, bool withRank)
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

    /// <summary>Each fact stays on one line when the caption wraps.</summary>
    private static string Join(IEnumerable<string> facts) => string.Join(", ", facts.Select(MainViewModel.Unbroken));

    private static int PlaceOf(GameRecord game) => game is { IsBattlegrounds: true, IsAbandoned: false } ? Math.Max(0, game.Placement) : 0;

    /// <summary>Win or Loss (a Battlegrounds place in the top half wins), else the record's own result.</summary>
    private static string ResultKeyOf(GameRecord game) =>
        PlaceOf(game) is > 0 and var place ? place <= (game.Mode == "Duos" ? 2 : 4) ? "Win" : "Loss" : game.Result;

    private static string DayTitle(DateTime day, DateTime today) =>
        day == today ? Loc.T("Main.Home.Day.Today")
        : day == today.AddDays(-1) ? Loc.T("Main.Home.Day.Yesterday")
        : day.ToString(Loc.T(day.Year == today.Year ? "Main.Home.Day.Format" : "Main.Home.Day.FormatYear"), Loc.DateCulture);

    private static string DaySummary(List<GameRecord> games)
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

    private static DateTime Local(DateTime at) => at.Kind == DateTimeKind.Utc ? at.ToLocalTime() : at;
}
