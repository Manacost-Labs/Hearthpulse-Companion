using System.Globalization;
using System.Text;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Home;

namespace Hearthpulse.Tests;

/// <summary>
/// Home's models (docs/home-table.md): what the stage, the rows by day and the band say for a Battlegrounds, a Duos, a
/// ranked and an Arena game, with and without a saved table, and where the one-element strips put their items.
/// </summary>
public sealed class HomeTableTests
{
    private static readonly DateTime Today = new(2026, 12, 20);

    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream(Encoding.UTF8.GetBytes("""
        [{"id":"HERO_BG","name":"Genn","type":"HERO"},{"id":"M1","name":"Murloc","type":"MINION","cost":1,"attack":2,"health":1},
        {"id":"S1","name":"Bolt","type":"SPELL","cost":1},{"id":"S2","name":"Wave","type":"SPELL","cost":2},{"id":"S3","name":"Storm","type":"SPELL","cost":3},
        {"id":"S4","name":"Frost","type":"SPELL","cost":4},{"id":"S5","name":"Fire","type":"SPELL","cost":5},{"id":"S6","name":"Arcane","type":"SPELL","cost":6},
        {"id":"S7","name":"Nova","type":"SPELL","cost":7}]
        """)));

    private static GameRecord Game(string mode, DateTime at, string result = "Win", int place = 0) => new()
    {
        Key = $"{mode}-{at:MMddHHmm}", StartedAt = at, EndedAt = at.AddMinutes(12), Mode = mode, Result = result, Placement = place, Turns = 9,
        HeroCardId = mode is "Battlegrounds" or "Duos" ? "HERO_BG" : "",
    };

    private static string Board(int minions, bool golden = false) =>
        "[" + string.Join(',', Enumerable.Repeat("{\"id\":\"M1\",\"atk\":4,\"hp\":3,\"gold\":" + (golden ? "true" : "false") + "}", minions)) + "]";

    private static string Played(params string[] ids) => GameCards.TurnsJson(ids.Select((id, i) => new CardTurn(id, i + 1)).ToList())!;

    [Fact]
    public void A_battlegrounds_game_leaves_its_board_and_says_so_when_none_was_saved()
    {
        var table = HomeTable.Of(Game("Battlegrounds", Today, place: 2) with { FinalBoard = Board(7, golden: true) }, Cards);
        Assert.Equal((7, false, string.Empty), (table.Minions.Count, table.HasCards, table.Missing));
        var golden = Loc.F("Match.Round.Golden", "Murloc");
        Assert.Equal((golden + " · 4/3", Loc.F("Main.Home.Minion.Spoken", golden, 4, 3)), (table.Minions[0].Tip, table.Minions[0].Spoken));

        // A game that ended on an empty board, or before boards were saved: one line, no empty frames.
        var none = HomeTable.Of(Game("Battlegrounds", Today, place: 8), Cards);
        Assert.Equal((false, false, Loc.T("Stats.Bg.NoBoard"), Loc.T("Stats.Bg.NoBoard")), (none.HasMinions, none.HasCards, none.Missing, none.Spoken));
    }

    [Fact]
    public void Another_game_leaves_the_cards_the_player_played_once_each_in_their_order()
    {
        var table = HomeTable.Of(Game("Ranked", Today) with { CardsPlayed = Played("S2", "S1", "S2", "UNKNOWN", "S3") }, Cards);
        Assert.Equal(["S2", "S1", "S3"], table.Cards.Select(c => c.CardId));
        Assert.Equal((string.Empty, string.Empty, "Wave, Bolt, Storm"), (table.More, table.Missing, table.Spoken));

        var many = HomeTable.Of(Game("Arena", Today) with { CardsPlayed = Played("S1", "S2", "S3", "S4", "S5", "S6", "S7", "M1") }, Cards);
        Assert.Equal((HomeTable.CardsShown, "+2"), (many.Cards.Count, many.More));

        var none = HomeTable.Of(Game("Ranked", Today), Cards);
        Assert.Equal((false, false, Loc.T("Main.Home.NoCards")), (none.HasMinions, none.HasCards, none.Missing));
    }

    [Theory]
    [InlineData("Battlegrounds", 4, "Win")]
    [InlineData("Battlegrounds", 5, "Loss")]
    [InlineData("Duos", 2, "Win")]
    [InlineData("Duos", 3, "Loss")]
    public void The_stage_shows_the_place_in_the_colour_of_its_half(string mode, int place, string result)
    {
        var game = Game(mode, Today.AddHours(18), place: place) with { RatingBefore = 6000, RatingAfter = 6045, FinalBoard = Board(3) };
        var stage = HomeGames.Of([game], [game], Cards, Today).Stage!;
        Assert.Equal((MainViewModel.Ordinal(place), true, result, "Genn"), (stage.Place, stage.IsPlace, stage.ResultKey, stage.Name));
        Assert.Equal((Loc.F("Main.Home.Stage.Rating", 6045), 45, true), (stage.Rating, stage.RatingValue, stage.CanShare));
        // Solo is what a board and a place already say; Duos is named.
        Assert.Equal(mode == "Duos", stage.Caption.Contains(MainViewModel.Unbroken(MainViewModel.ModeOf(game)), StringComparison.Ordinal));
    }

    [Fact]
    public void A_board_shown_under_a_title_names_its_hero_and_day_on_one_line()
    {
        var game = Game("Battlegrounds", new DateTime(2026, 12, 9, 18, 0, 0), place: 2) with { FinalBoard = Board(3) };
        var stage = HomeGames.StageOf(game, Cards, today: null, "The strongest board");
        Assert.Equal(("The strongest board", GameWords.Join(["Genn", new DateTime(2026, 12, 9).ToString("d MMMM", Loc.DateCulture)])), (stage.Name, stage.Caption));
    }

    [Fact]
    public void A_ranked_and_an_arena_game_show_the_result_in_words_and_no_board_to_share()
    {
        var ranked = Game("Ranked", Today.AddDays(-1)) with { PlayerClass = "MAGE", OpponentClass = "WARRIOR", DeckName = "Quest", Format = "FT_STANDARD", Rank = "Diamond 5" };
        var stage = HomeGames.Of([ranked], [ranked], Cards, Today).Stage!;
        Assert.Equal((MainViewModel.ResultText("Win"), false, "Quest", false), (stage.Place, stage.IsPlace, stage.Name, stage.CanShare));
        Assert.Contains(MainViewModel.Unbroken("Diamond 5"), stage.Caption, StringComparison.Ordinal);

        // An Arena deck has no name of its own, and the record's rank is the ladder's.
        var arena = ranked with { Key = "arena", Mode = "Arena", DeckName = "Deck", Result = "Loss" };
        stage = HomeGames.Of([arena], [arena], Cards, Today).Stage!;
        Assert.Equal((MainViewModel.ResultText("Loss"), Hearthpulse.UI.Overlay.OverlayViewModel.ClassName("MAGE")), (stage.Place, stage.Name));
        Assert.DoesNotContain(MainViewModel.Unbroken("Diamond 5"), stage.Caption, StringComparison.Ordinal);

        // Left before the end: no place, whatever the record carries.
        var left = Game("Battlegrounds", Today, GameRecord.AbandonedResult, 3);
        Assert.False(HomeGames.Of([left], [left], Cards, Today).Stage!.IsPlace);
    }

    [Fact]
    public void The_games_before_the_last_stand_by_day_with_the_whole_days_figures()
    {
        GameRecord[] recent =
        [
            Game("Battlegrounds", Today.AddHours(20), place: 1), Game("Battlegrounds", Today.AddHours(19), place: 3), Game("Ranked", Today.AddHours(18), "Loss"),
            Game("Ranked", Today.AddDays(-1).AddHours(20)), Game("Ranked", Today.AddDays(-9).AddHours(20)),
        ];
        var home = HomeGames.Of(recent, recent, Cards, Today);

        Assert.Equal(recent[0].Key, home.Stage!.Key);
        Assert.Equal(recent.Skip(1).Select(g => g.Key), home.Days.SelectMany(d => d.Games).Select(g => g.Key));
        Assert.Equal([Loc.T("Main.Home.Day.Today"), Loc.T("Main.Home.Day.Yesterday")], home.Days.Take(2).Select(d => d.Title));
        // The stage's game counts in its day too.
        Assert.Equal(string.Join(", ", Loc.P("Stats.Games", 3), "0–1", Loc.F("Main.Home.Day.AvgPlace", 2.0)), home.Days[0].Summary);
        Assert.Equal(("3", string.Empty), (home.Days[0].Games[0].Place, home.Days[0].Games[0].ResultGlyph));
        Assert.True(home.Days[0].Games[1] is { Place: "", Lost: true, ResultGlyph.Length: > 0 });

        Assert.Same(HomeGames.None, HomeGames.Of([], [], Cards, Today));
    }

    private static RatingPoint[] Ratings(int games) => Enumerable.Range(0, games).Select(i => new RatingPoint(Today.AddDays(i - games), 6000 + (i * 10))).ToArray();

    [Fact]
    public void The_band_shows_the_rating_with_its_change_and_the_weeks_places()
    {
        GameRecord[] games = [Game("Battlegrounds", Today, place: 2), Game("Battlegrounds", Today.AddDays(-1), place: 5), Game("Duos", Today.AddDays(-2), place: 1), Game("Battlegrounds", Today.AddDays(-20), place: 8)];
        var band = HomeBand.Of(games, Ratings(3), duos: false, now: "", note: "", Today);
        Assert.Equal((6020.ToString("N0", CultureInfo.CurrentCulture), Loc.T("Main.Home.Band.Solo"), Loc.F("Main.Home.Band.AllTime", 20)), (band.Main!.Value, band.Main.Line1, band.Main.Line2));
        Assert.True(band.HasLine);
        // The places of this week's solo games alone: 2 and 5.
        Assert.Equal([3.5.ToString("0.0", CultureInfo.CurrentCulture), 0.5.ToString("P0", CultureInfo.CurrentCulture)], band.Figures.Select(f => f.Value));

        // The first game counts too: the change is from the rating before it.
        var read = Ratings(3);
        read[0] = read[0] with { Before = 5950 };
        Assert.Equal(Loc.F("Main.Home.Band.AllTime", 70), HomeBand.Of(games, read, duos: false, now: "", note: "", Today).Main!.Line2);

        // The live rating wins over the history's; a line of the most games it reads names them.
        band = HomeBand.Of(games, Ratings(HomeBand.RatingGames), duos: false, now: "7,000", note: "off", Today);
        Assert.Equal(("7,000", Loc.F("Main.Home.Band.LastGames", (HomeBand.RatingGames - 1) * 10, HomeBand.RatingGames), "off"), (band.Main!.Value, band.Main.Line2, band.Note));

        // Duos: its own rating and places, top 2 of four teams.
        band = HomeBand.Of(games, Ratings(1), duos: true, now: "", note: "", Today);
        Assert.Equal((Loc.T("Main.Home.Band.Duos"), string.Empty, false), (band.Main!.Line1, band.Main.Line2, band.HasLine));
        Assert.Equal([Loc.T("Main.Home.Band.AvgPlaceDuos"), Loc.F("Main.Home.Band.Top", 2)], band.Figures.Select(f => f.Line1));
    }

    [Fact]
    public void Without_a_rating_the_band_shows_the_rank_or_why_there_is_none()
    {
        var ranked = Game("Ranked", Today) with { Rank = "Diamond 5" };
        var bg = Game("Battlegrounds", Today.AddDays(-1), place: 3);

        var band = HomeBand.Of([ranked, bg], [], duos: false, now: "", note: "off", Today);
        Assert.Equal(("Diamond 5", string.Empty), (band.Main!.Value, band.Note));

        // A Battlegrounds player is told: the reason the client is not read, else when the rating comes.
        Assert.Equal((null, "off"), (HomeBand.Of([bg, ranked], [], false, "", "off", Today).Main, HomeBand.Of([bg, ranked], [], false, "", "off", Today).Note));
        Assert.Equal(Loc.T("Main.Home.Band.NoRating"), HomeBand.Of([bg], [], false, "", "", Today).Note);

        // Back from a break: the month's figures; after a longer one none.
        Assert.All(HomeBand.Of([ranked], [], false, "", "", Today.AddDays(12)).Figures, f => Assert.Equal(Loc.T("Main.Home.Band.Month"), f.Line2));
        Assert.Empty(HomeBand.Of([ranked], [], false, "", "", Today.AddDays(60)).Figures);
    }

    [Fact]
    public void A_strip_is_drawn_smaller_rather_than_cut_and_finds_the_item_under_the_pointer()
    {
        var row = new StripLayout(7, 100, 10, Lead: 5);
        Assert.Equal(765, row.Width);
        Assert.Equal((1.0, 1.0, 0.5), (row.ScaleIn(double.PositiveInfinity), row.ScaleIn(765), row.ScaleIn(382.5)));
        Assert.Equal((5.0, 57.5), (row.LeftOf(0, 1), row.LeftOf(1, 0.5)));
        Assert.Equal((-1, 0, -1, 1, 6, -1), (row.IndexAt(2, 1), row.IndexAt(6, 1), row.IndexAt(110, 1), row.IndexAt(116, 1), row.IndexAt(764, 1), row.IndexAt(766, 1)));
        Assert.Equal(1, row.IndexAt(58, 0.5));

        // Overlapping items: the later one lies on top; the last one is whole.
        var overlap = new StripLayout(3, 50, -10);
        Assert.Equal((130.0, 1, 2), (overlap.Width, overlap.IndexAt(45, 1), overlap.IndexAt(125, 1)));
        Assert.Equal((0.0, -1), (new StripLayout(0, 50, 5).Width, new StripLayout(0, 50, 5).IndexAt(1, 1)));
    }

    [Fact]
    public void A_trend_line_spans_its_box_and_a_flat_one_runs_through_the_middle()
    {
        var points = TrendGeometry.Of([10, 30, 20], 108, 48);
        Assert.Equal([(4.0, 44.0), (54.0, 4.0), (104.0, 24.0)], points);
        Assert.All(TrendGeometry.Of([5, 5], 108, 48), p => Assert.Equal(24, p.Y));
        Assert.Empty(TrendGeometry.Of([5], 108, 48));
        Assert.Empty(TrendGeometry.Of([5, 6], 6, 48));
    }
}
