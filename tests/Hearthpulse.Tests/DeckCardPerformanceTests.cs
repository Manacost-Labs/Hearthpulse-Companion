using Hearthpulse.Core.Data;
using Hearthpulse.Core.Stats;

namespace Hearthpulse.Tests;

/// <summary>The numbers behind the deck page's card table: points against the deck, the call-out and the baseline.</summary>
public sealed class DeckCardPerformanceTests
{
    [Theory]
    [InlineData(0.60, 0.55, 5)]
    [InlineData(0.596, 0.546, 5)] // printed 60 % and 55 %
    [InlineData(0.594, 0.546, 4)] // printed 59 % and 55 %: four points, though the raw gap is 4.8
    [InlineData(0.30, 0.55, -25)]
    [InlineData(0.50, 0.50, 0)]
    public void Points_are_the_difference_of_the_percentages_as_the_page_prints_them(double rate, double deck, int expected) =>
        Assert.Equal(expected, DeckDetails.Points(rate, deck));

    [Fact]
    public void Points_need_both_rates()
    {
        Assert.Null(DeckDetails.Points(null, 0.5));
        Assert.Null(DeckDetails.Points(0.5, null));
    }

    [Theory]
    [InlineData(5, 1)]
    [InlineData(4, 0)]
    [InlineData(0, 0)]
    [InlineData(-4, 0)]
    [InlineData(-5, -1)]
    [InlineData(null, 0)]
    public void The_verdict_calls_out_five_points_either_way(int? points, int expected) =>
        Assert.Equal(expected, DeckDetails.Verdict(points));

    [Fact]
    public void The_baseline_is_the_win_rate_of_the_games_that_saved_card_data()
    {
        static GameRecord Game(string key, string result, bool cards) => new()
        {
            Key = key, StartedAt = new DateTime(2026, 12, 1, 12, 0, 0), Result = result, CardsDrawn = cards ? "[]" : null,
        };

        // Two games with cards (one win, one loss) and two older losses without: the old games do not drag the baseline down.
        var games = new[] { Game("a", "Win", true), Game("b", "Loss", true), Game("c", "Loss", false), Game("d", "Loss", false) };
        Assert.Equal(0.5, DeckDetails.CardBaseline(games));
        Assert.Null(DeckDetails.CardBaseline([Game("e", "Win", false)]));
    }
}
