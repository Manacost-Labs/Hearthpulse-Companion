using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>The details of the overlay's tokens: closed until asked for, one switch each, kept in the settings.</summary>
public sealed class OverlayDetailsTests
{
    [Fact]
    public void Details_are_closed_by_default_and_a_click_opens_only_its_own()
    {
        var settings = new AppSettings();
        var model = new OverlayViewModel();
        var saved = 0;
        model.BgHubChanged += () => saved++;
        model.Update(LiveSnapshot.Empty, CardDb.Empty, settings, null);
        Assert.Equal((false, false, false), (model.ArchetypeOpen, model.GraveyardOpen, model.ArenaOpen));
        var closedTip = model.GraveyardTip;

        model.ToggleDetails.Execute("graveyard");

        Assert.Equal((false, true, false), (model.ArchetypeOpen, model.GraveyardOpen, model.ArenaOpen));
        Assert.Equal(["graveyard"], settings.OpenDetails);
        Assert.Equal(1, saved);
        Assert.NotEqual(closedTip, model.GraveyardTip);

        model.ToggleDetails.Execute("graveyard");
        Assert.False(model.GraveyardOpen);
        Assert.Empty(settings.OpenDetails);
    }

    [Fact]
    public void Open_details_come_back_with_the_settings()
    {
        var model = new OverlayViewModel();
        model.Update(LiveSnapshot.Empty, CardDb.Empty, new AppSettings { OpenDetails = ["arena-draft", "opponent-archetype"] }, null);
        Assert.Equal((true, false, true), (model.ArchetypeOpen, model.GraveyardOpen, model.ArenaOpen));
    }

    [Fact]
    public void A_timer_of_a_turn_that_never_ran_has_nothing_to_show()
    {
        Assert.False(TurnTimerSide.Idle.Known);
        Assert.Equal("0:09", new TurnTimerSide("You", true, true, "1:06", "0:09 left", "", "0:09").Number);
        Assert.Equal("1:06", new TurnTimerSide("You", true, false, "1:06", "of 1:15", "", "").Number);
    }
}
