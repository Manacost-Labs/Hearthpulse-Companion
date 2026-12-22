using System.Windows;
using System.Windows.Media;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using AvaLayout = Hearthpulse.UI.Overlay.MedalLayout;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>The grade medal (one rule for the hero, the trinket, the choice, the Arena pick and the mulligan) and the player's mark on it.</summary>
[Collection(MotionCollection.Name)]
public sealed class GradeMedalTests
{
    [Fact]
    public void A_better_letter_has_a_longer_arc_and_no_letter_none()
    {
        var arcs = new[] { "S", "A", "B", "C", "D", "E" }.Select(MedalLayout.Arc).ToList();
        Assert.Equal(arcs.OrderByDescending(a => a), arcs);
        Assert.Equal(arcs.Count, arcs.Distinct().Count());
        Assert.Equal((1.0, 0.0), (arcs[0], MedalLayout.Arc(null)));
        // A taken medal differs in size as well as in its fill.
        Assert.True(MedalLayout.Of(take: true).Radius > MedalLayout.Of(take: false).Radius);
    }

    [Theory]
    [InlineData(0.6, 1)]
    [InlineData(1.0, 1)]
    [InlineData(1.25, 1)]
    [InlineData(1.6, 0.78125)]
    public void A_medal_stops_growing_past_its_largest_scale(double scale, double zoom)
    {
        Assert.Equal(zoom, MedalLayout.Zoom(scale), 9);
        Assert.Equal(zoom, AvaLayout.Zoom(scale), 9);
    }

    /// <summary>What a medal draws stays in its cell (nothing cut, nothing on the next card), and only that takes the mouse.</summary>
    [Fact]
    public void Wpf_medal_draws_inside_its_cell_and_takes_the_mouse_only_where_drawn() => WpfThread.RunThemed(() =>
    {
        foreach (var take in new[] { true, false })
        {
            foreach (var (letter, value) in new[] { ("S", "53"), ("B", "+10,4"), ("A", "100,0 %"), ("", "") })
            {
                var medal = new GradeMedal { Letter = letter, Value = value, Take = take, Mark = PlayerMark.Kept, Lit = true };
                medal.Measure(new Size(400, 400));
                medal.Arrange(new Rect(medal.DesiredSize));
                medal.UpdateLayout();
                Assert.Equal(new Size(MedalLayout.Width, MedalLayout.Height), medal.DesiredSize);
                var drawn = VisualTreeHelper.GetContentBounds(medal);
                Assert.True(new Rect(medal.DesiredSize).Contains(drawn), $"{letter} {value}, take {take}: draws {drawn}");
                Assert.NotNull(VisualTreeHelper.HitTest(medal, new Point(MedalLayout.Width / 2, MedalLayout.Of(take).Middle)));
                Assert.Null(VisualTreeHelper.HitTest(medal, new Point(2, 2)));
            }
        }
    });

    [Theory]
    [InlineData(Loc.English, "Grade A: 3.90, recommended", "Grade A", "Not enough data for a grade")]
    [InlineData(Loc.Russian, "Оценка A: 3.90, рекомендуется", "Оценка A", "Мало данных для оценки")]
    public void A_medal_says_its_grade_and_advice_in_words(string language, string taken, string copy, string none)
    {
        Loc.Instance.SetLanguage(language);
        try
        {
            Assert.Equal((taken, copy, none), (MedalLayout.Name("A", "3.90", true), MedalLayout.Name("A", null, false), MedalLayout.Name(null, null, false)));
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    /// <summary>
    /// The mulligan: a letter and points on every card, the kept ones filled; the player's mark comes with their first
    /// click, goes with a new hand, and never changes the grade or the advice.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Mulligan_medals_show_the_players_choice_only_after_a_click(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfOverlay() : new AvaOverlay();
        var mulligan = new MulliganView("Deck", 0.5,
        [
            new MulliganCardStat(1, "A", "Alpha", null, 0.6, 0.1, 900) { Call = MulliganCall.Keep, Edge = 0.081 },
            new MulliganCardStat(2, "B", "Beta", null, 0.55, 0.05, 900) { Call = MulliganCall.Keep, Edge = 0.02 },
            new MulliganCardStat(3, "C", "Gamma", null, 0.45, -0.05, 900) { Call = MulliganCall.Mulligan, Edge = -0.04 },
        ], "Source")
        { CardBaseline = 0.5, Recommended = [1, 2] };
        var constructed = MulliganReplay.DeckSample(CardDb.Empty, near: false)! with { Mulligan = mulligan };
        void Update(ConstructedView view) => model.Update(LiveSnapshot.Empty with { Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED", Constructed = view }, CardDb.Empty, new AppSettings(), null);
        List<(string, bool, string)> Medals() => ((IEnumerable<dynamic>)model.MulliganCards).Select(c => ((string)c.Letter, (bool)c.Take, (string)c.Mark.ToString())).ToList();

        Update(constructed);
        // Several can be filled at once.
        Assert.Equal([("S", true, "None"), ("B", true, "None"), ("D", false, "None")], Medals());
        var first = ((IEnumerable<dynamic>)model.MulliganCards).First();
        Assert.StartsWith("Alpha · Keep\n", (string)first.Tooltip, StringComparison.Ordinal);
        Assert.Contains("S +8.0 · A +5.0 · B +1.5 · C −1.5", ((string)first.Tooltip).Replace(',', '.'), StringComparison.Ordinal);
        var impact = (string)model.MulliganImpact;
        Assert.Equal((true, false), ((bool)model.MulliganImpactGood, (bool)model.MulliganImpactBad));
        Assert.StartsWith(Loc.F("Mulligan.Impact", impact), (string)model.MulliganDetails, StringComparison.Ordinal);

        model.ToggleMulliganCard.Execute(2);
        Assert.Equal([("S", true, "Kept"), ("B", true, "Replaced"), ("D", false, "Replaced")], Medals());
        Assert.EndsWith(", you replace it", (string)((IEnumerable<dynamic>)model.MulliganCards).ElementAt(1).AccessibleName, StringComparison.Ordinal);
        Assert.NotEqual(impact, (string)model.MulliganImpact);
        // Below the best keeps the token is no longer filled, and red only with a minus.
        Assert.False((bool)model.MulliganImpactGood);
        Assert.Equal(((string)model.MulliganImpact).StartsWith('−'), (bool)model.MulliganImpactBad);

        model.ToggleMulliganCard.Execute(2);
        Assert.Equal([("S", true, "Kept"), ("B", true, "Kept"), ("D", false, "Replaced")], Medals());
        Assert.Equal(impact, (string)model.MulliganImpact);

        Update(constructed with { Mulligan = mulligan with { Cards = [.. mulligan.Cards.Select(c => c with { EntityId = c.EntityId + 10 })], Recommended = [11, 12] } });
        Assert.All(Medals(), m => Assert.Equal("None", m.Item3));
    }

    /// <summary>The number of a token that did not animate is whole at once; with motion off nothing is started.</summary>
    [Fact]
    public void Wpf_token_starts_no_motion_with_motion_off() => WpfThread.RunThemed(() =>
    {
        var saved = Hearthpulse.App.Infrastructure.Motion.Reduced;
        try
        {
            Hearthpulse.App.Infrastructure.Motion.Reduced = true;
            var token = new ValueToken { Text = "+1,0 %" };
            token.Text = "+2,0 %";
            Assert.False(token.HasAnimatedProperties);
            Assert.Equal(1, token.Opacity);
        }
        finally
        {
            Hearthpulse.App.Infrastructure.Motion.Reduced = saved;
        }
    });
}
