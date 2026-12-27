using Hearthpulse.Core;

namespace Hearthpulse.Tests;

public sealed class OverlayViewLifeTests
{
    private static readonly DateTime Closed = new(2026, 12, 28, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Panels_go_once_a_minute_after_the_game_window()
    {
        var life = new OverlayViewLife();
        Assert.False(life.ReleaseDue(gameWindow: true, Closed));
        Assert.False(life.ReleaseDue(gameWindow: false, Closed));
        Assert.False(life.ReleaseDue(gameWindow: false, Closed + MemoryTrimmer.HiddenWindowRelease - TimeSpan.FromMilliseconds(1)));
        Assert.True(life.ReleaseDue(gameWindow: false, Closed + MemoryTrimmer.HiddenWindowRelease));
        Assert.False(life.ReleaseDue(gameWindow: false, Closed + MemoryTrimmer.HiddenWindowRelease * 10));
    }

    [Fact]
    public void A_game_back_within_the_minute_keeps_its_panels_and_the_wait_starts_over()
    {
        var life = new OverlayViewLife();
        Assert.False(life.ReleaseDue(gameWindow: false, Closed));
        var back = Closed + MemoryTrimmer.HiddenWindowRelease - TimeSpan.FromSeconds(1);
        Assert.False(life.ReleaseDue(gameWindow: true, back));
        Assert.False(life.ReleaseDue(gameWindow: false, back + TimeSpan.FromSeconds(2)));
        Assert.True(life.ReleaseDue(gameWindow: false, back + TimeSpan.FromSeconds(2) + MemoryTrimmer.HiddenWindowRelease));
    }
}
