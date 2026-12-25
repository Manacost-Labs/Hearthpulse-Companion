using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Stats;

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
    /// <summary>A deck and not a game: its win rate, its record and the cards it is known by.</summary>
    public bool IsDeck { get; init; }

    /// <summary>There is a page behind the stage; an Arena run has none.</summary>
    public bool CanOpen { get; init; } = true;

    /// <summary>Only a saved board makes a picture to share.</summary>
    public bool CanShare => Table.HasMinions;

    /// <summary>The words of a stage read from left to right, for a screen reader.</summary>
    public string Spoken => string.Join(", ", new[] { Place, Name, Caption, Rating, RatingChange }.Where(s => s.Length > 0));

    public string TableTitle => IsDeck ? Loc.F("Main.Home.Deck.Spoken", Name) : Table.TitleOf($"{Name}, {Place}");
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

        var days = recent.ToLookup(g => GameWords.Local(g.StartedAt).Date);
        return new HomeGames(
            StageOf(shown[0], cards, today),
            shown.Skip(1)
                .GroupBy(g => GameWords.Local(g.StartedAt).Date)
                .Select(day => new HomeDay(GameWords.DayTitle(day.Key, today), GameWords.DaySummary(days[day.Key].ToList()), day.Select(g => RowOf(g, cards)).ToList()))
                .ToList());
    }

    /// <param name="game">The game on the stage.</param>
    /// <param name="cards">The card data.</param>
    /// <param name="today">The local day it is, for "Today at 14:05"; null writes the date.</param>
    /// <param name="title">What the board is known for; the caption is then the hero's name and the day, one line.</param>
    internal static HomeStage StageOf(GameRecord game, CardDb cards, DateTime? today, string? title = null)
    {
        var at = GameWords.Local(game.StartedAt);
        var time = at.ToString("HH:mm", CultureInfo.CurrentCulture);
        var name = GameWords.NameOf(game, cards);
        var when = at.Date == today ? Loc.F("Main.Home.Stage.Today", time)
            : at.Date == today?.AddDays(-1) ? Loc.F("Main.Home.Stage.Yesterday", time)
            : Loc.F("Main.Home.Stage.Day", at.ToString("d MMMM", Loc.DateCulture), time);
        var place = GameWords.PlaceOf(game);
        return new HomeStage(
            game.Key,
            place > 0 ? MainViewModel.Ordinal(place) : MainViewModel.ResultText(game.Result),
            place > 0,
            GameWords.ResultKeyOf(game),
            MainViewModel.HeroOf(game),
            title ?? name,
            GameWords.Join(title is null ? [when, .. GameWords.FactsOf(game, withRank: true)] : [name, at.ToString("d MMMM", Loc.DateCulture)]),
            game.RatingAfter is > 0 and var rating ? Loc.F("Main.Home.Stage.Rating", rating) : string.Empty,
            MainViewModel.ChangeText(game.RatingDelta),
            game.RatingDelta ?? 0,
            HomeTable.Of(game, cards),
            game.Replay);
    }

    private static HomeGameRow RowOf(GameRecord game, CardDb cards)
    {
        var place = GameWords.PlaceOf(game);
        var time = GameWords.Local(game.StartedAt).ToString("HH:mm", CultureInfo.CurrentCulture);
        var facts = GameWords.FactsOf(game, withRank: false).ToList();
        return new HomeGameRow(
            game.Key,
            place > 0 ? place.ToString(CultureInfo.CurrentCulture) : string.Empty,
            place > 0 ? MainViewModel.Ordinal(place) : MainViewModel.ResultText(game.Result),
            GameWords.ResultKeyOf(game),
            MainViewModel.HeroOf(game),
            GameWords.NameOf(game, cards),
            GameWords.Join([.. facts, .. GameWords.LengthOf(game)]),
            GameWords.Join([.. facts, time]),
            time,
            MainViewModel.ChangeText(game.RatingDelta),
            game.RatingDelta ?? 0,
            HomeTable.Of(game, cards));
    }
}
