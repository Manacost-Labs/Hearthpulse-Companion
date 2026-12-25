using Hearthpulse.UI.Main.Match;

namespace Hearthpulse.Tests;

/// <summary>The turns under the match page's table: how many a row takes and how wide each is.</summary>
public sealed class MatchRibbonLayoutTests
{
    [Theory]
    [InlineData(15, 924, 15, 58)] // room to spare: the widest, one row
    [InlineData(19, 924, 19, 48)] // narrower before a second row
    [InlineData(30, 924, 15, 58)] // two rows of the same length, no lone turn on the last one
    [InlineData(1, 924, 1, 58)]
    [InlineData(9, 312, 5, 58)] // phone width
    public void A_row_takes_equal_shares_of_the_turns(int count, double room, int perRow, double width) =>
        Assert.Equal((perRow, width), MatchRibbonLayout.Fit(count, room));

    [Fact]
    public void Every_width_keeps_the_portraits_apart_and_inside_the_page()
    {
        for (var room = 200; room < 1300; room += 7)
        {
            for (var count = 1; count <= 60; count++)
            {
                var (perRow, width) = MatchRibbonLayout.Fit(count, room);
                Assert.InRange(width, MatchRibbonLayout.Least, MatchRibbonLayout.Most);
                Assert.True(perRow * width <= room, $"{count} turns in {room}");
            }
        }
    }

    [Fact]
    public void No_turns_or_no_limit_is_one_row() =>
        Assert.Equal(((1, MatchRibbonLayout.Most), (12, MatchRibbonLayout.Most)), (MatchRibbonLayout.Fit(0, 900), MatchRibbonLayout.Fit(12, double.PositiveInfinity)));
}
