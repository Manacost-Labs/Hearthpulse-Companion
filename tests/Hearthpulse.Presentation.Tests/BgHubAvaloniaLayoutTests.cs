using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// AC6 and AC7 of task 2026-12-05 in Avalonia with real text (Skia and the app's fonts, <see cref="AvaloniaSkia"/>): in
/// Russian and English the "bg-hub" card is 272 wide folded and open, at most 600 high with a long Library list, and the
/// turn and the three tabs lie side by side in it with no label cut, on every tab.
/// </summary>
public sealed class BgHubAvaloniaLayoutTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Avalonia_hub_strip_and_card_fit_272_with_real_text(bool russian) => AvaloniaSkia.Run(() =>
    {
        Loc.Instance.SetLanguage(russian ? Loc.Russian : Loc.English);
        var window = new Window { Width = 400, Height = 1000 };
        try
        {
            var cards = BgLobbyPanelTests.SeasonCards();
            var model = new OverlayViewModel();
            model.Update(BgHubScenes.Lobby(cards, mmr: false, timewarp: BgPoolScenes.Timewarp(cards, OwnStatsState.Ok)), cards, new AppSettings(), null);
            var panel = new BgHubPanel { DataContext = model, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            window.Content = panel;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var card = panel.FindControl<Border>("HubCard")!;
            Assert.Equal((272d, 53d), (card.Bounds.Width, card.Bounds.Height));
            StripFits(panel, card);

            model.SelectTier.Execute(1);
            model.ShowHubTier.Execute(2);
            model.ShowHubTier.Execute(3);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(272, card.Bounds.Width);
            Assert.InRange(card.Bounds.Height, 400, 600);
            StripFits(panel, card);

            foreach (var open in new Action[] { () => model.HubOnStrategies = true, () => model.HubOnTimewarp = true })
            {
                open();
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(272, card.Bounds.Width);
                Assert.InRange(card.Bounds.Height, 53, 600);
                StripFits(panel, card);
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Loc.Instance.SetLanguage(Loc.English);
        }
    });

    /// <summary>
    /// The turn and the three tabs lie side by side inside the card, no tab narrower than its label wants; the last button's
    /// plate stands as far in from the card's side as from the screen's edge above it (4).
    /// </summary>
    private static void StripFits(BgHubPanel panel, Border card)
    {
        var turn = panel.FindControl<StackPanel>("TurnBlock")!;
        var tabs = new[] { "LibraryTab", "StrategiesTab", "TimewarpTab" }.Select(n => panel.FindControl<ToggleButton>(n)!).ToList();
        Assert.All(tabs, t => Assert.True(t.IsVisible));
        var turnLeft = turn.TranslatePoint(default, card)!.Value.X;
        var turnRight = turn.TranslatePoint(new Point(turn.Bounds.Width, 0), card)!.Value.X;
        var tabsLeft = tabs[0].TranslatePoint(default, card)!.Value.X;
        var tabsRight = tabs[2].TranslatePoint(new Point(tabs[2].Bounds.Width, 0), card)!.Value.X;
        Assert.True(turnLeft >= 0 && turnRight <= tabsLeft && tabsRight <= card.Bounds.Width,
            $"turn ends at {turnRight}, tabs {tabsLeft}-{tabsRight} in {card.Bounds.Width}");
        var plate = tabs[2].GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Plate");
        Assert.Equal(new Point(card.Bounds.Width - 1 - 4, 4), plate.TranslatePoint(new Point(plate.Bounds.Width, 0), card));
        var turnWants = turn.Children.Max(c => { c.Measure(Size.Infinity); return c.DesiredSize.Width; });
        Assert.True(turnWants <= turn.Bounds.Width + 0.5, $"turn: {turnWants} > {turn.Bounds.Width}");
        foreach (var tab in tabs)
        {
            var label = tab.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "Label");
            label.Measure(Size.Infinity);
            var wanted = label.DesiredSize.Width - label.Margin.Left - label.Margin.Right;
            Assert.True(wanted <= label.Bounds.Width + 0.5, $"{AutomationProperties.GetName(tab)}: {wanted} > {label.Bounds.Width}");
            ButtonTakesItsWholeArea(tab);
        }
    }

    /// <summary>
    /// A tab reads and works as a button (owner, 2026-12-22): a bordered plate with a glyph over the name, at least 54 x 52,
    /// and a click anywhere in it, up to the screen's edge above the plate, is the tab's.
    /// </summary>
    private static void ButtonTakesItsWholeArea(ToggleButton tab)
    {
        var name = AutomationProperties.GetName(tab);
        Assert.True(tab.Bounds.Width >= 54 && tab.Bounds.Height >= 52, $"{name}: {tab.Bounds.Size}");
        Assert.Equal(new Thickness(1), tab.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Plate").BorderThickness);
        Assert.False(string.IsNullOrEmpty(tab.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "Glyph").Text));
        // Hit tests read the last drawn frame.
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        foreach (var at in new[] { new Point(1, 1), new Point(tab.Bounds.Width - 1, 1), new Point(1, tab.Bounds.Height - 1), new Point(tab.Bounds.Width / 2, tab.Bounds.Height / 2) })
        {
            Assert.True(tab.InputHitTest(at) is not null, $"{name}: no hit at {at}");
        }
    }

    /// <summary>Without the Timewarped tab the two buttons take the free room, 104 wide each, and still leave the turn its own.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Avalonia_two_tabs_are_wider_buttons(bool russian) => AvaloniaSkia.Run(() =>
    {
        Loc.Instance.SetLanguage(russian ? Loc.Russian : Loc.English);
        var window = new Window { Width = 400, Height = 1000 };
        try
        {
            var cards = BgLobbyPanelTests.SeasonCards();
            var model = new OverlayViewModel();
            model.Update(BgHubScenes.Lobby(cards, mmr: false), cards, new AppSettings(), null);
            var panel = new BgHubPanel { DataContext = model };
            window.Content = panel;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.False(panel.FindControl<ToggleButton>("TimewarpTab")!.IsVisible);
            var card = panel.FindControl<Border>("HubCard")!;
            var turn = panel.FindControl<StackPanel>("TurnBlock")!;
            var tabs = new[] { "LibraryTab", "StrategiesTab" }.Select(n => panel.FindControl<ToggleButton>(n)!).ToList();
            Assert.All(tabs, t => Assert.Equal(104, t.Bounds.Width));
            Assert.All(tabs, ButtonTakesItsWholeArea);
            Assert.Equal(272, card.Bounds.Width);
            Assert.True(turn.TranslatePoint(new Point(turn.Bounds.Width, 0), card)!.Value.X + 8 <= tabs[0].TranslatePoint(default, card)!.Value.X);
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Loc.Instance.SetLanguage(Loc.English);
        }
    });
}
