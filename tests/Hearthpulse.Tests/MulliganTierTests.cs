using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>The letter on a mulligan medal: what keeping the card is worth, in win rate points.</summary>
public sealed class MulliganTierTests
{
    [Theory]
    [InlineData(0.12, "S")]
    [InlineData(0.08, "S")]
    [InlineData(0.0799, "S")] // shown as 8.0
    [InlineData(0.0794, "A")] // shown as 7.9
    [InlineData(0.05, "A")]
    [InlineData(0.049, "B")]
    [InlineData(0.015, "B")]
    [InlineData(0.014, "C")]
    [InlineData(0.0, "C")]
    [InlineData(-0.015, "C")]
    [InlineData(-0.016, "D")]
    [InlineData(-0.2, "D")]
    public void A_letter_follows_the_number_the_player_sees(double edge, string letter) => Assert.Equal(letter, MulliganGuide.TierOf(edge));

    [Fact]
    public void Without_a_number_there_is_no_letter() => Assert.Null(MulliganGuide.TierOf(null));

    [Fact]
    public void Letters_go_down_with_the_points() =>
        Assert.Equal(MulliganGuide.TierPoints.OrderByDescending(t => t.Points), MulliganGuide.TierPoints);

    [Fact]
    public void A_second_copy_takes_the_first_ones_letter_and_a_card_without_numbers_none()
    {
        var first = new MulliganCardStat(1, "A", "A", null, 0.6, 0.06, 1000) { Edge = 0.06 };
        var second = new MulliganCardStat(2, "A", "A", null, 0.6, 0.06, 1000) { Copy = 2 };
        var unknown = new MulliganCardStat(3, "B", "B", null, null, null, 0);
        var unknownSecond = new MulliganCardStat(4, "B", "B", null, null, null, 0) { Copy = 2 };
        var view = new MulliganView("Deck", 0.5, [first, second, unknown, unknownSecond], "source");

        Assert.Equal(["A", "A", null, null], view.Cards.Select(c => MulliganGuide.TierOf(view, c)));
    }
}
