using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The hub's row of buttons and the Library's panel in Avalonia with real text (Skia and the app's fonts,
/// <see cref="AvaloniaSkia"/>), in Russian and English: no name cut, the cards whole and two in a line on 16:9 and 4:3.
/// </summary>
public sealed class BgHubAvaloniaLayoutTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Avalonia_hub_opens_each_tabs_panel_under_its_buttons(bool russian) => AvaloniaSkia.Run(() =>
    {
        Loc.Instance.SetLanguage(russian ? Loc.Russian : Loc.English);
        var window = new Window { Width = 600, Height = 1080 };
        try
        {
            var cards = BgLobbyPanelTests.SeasonCards();
            var settings = new AppSettings();
            var model = new OverlayViewModel();
            model.ArrangeLeaderboard(1920, 1080, settings);
            model.Update(BgHubScenes.Lobby(cards, mmr: false, timewarp: BgPoolScenes.Timewarp(cards, OwnStatsState.Ok)), cards, settings, null);
            var panel = new BgHubPanel { DataContext = model, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            window.Content = panel;
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var open = panel.FindControl<Border>("OpenPanel")!;
            Assert.False(open.IsVisible);
            ButtonsStandInARow(panel, 3);

            model.SelectTier.Execute(1);
            model.ShowHubTier.Execute(2);
            model.ShowHubTier.Execute(3);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(265, open.Bounds.Width);
            Assert.InRange(open.Bounds.Height, 700, 980);
            Assert.Equal(new Point(panel.Bounds.Width, 54), open.TranslatePoint(new Point(open.Bounds.Width, 0), panel));
            WholeCards(open, 114);

            model.ArrangeLeaderboard(1440, 1080, settings);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((212d, 384d), (open.Bounds.Width, open.Bounds.Height));
            WholeCards(open, 92);

            foreach (var tab in new Action[] { () => model.HubOnStrategies = true, () => model.HubOnTimewarp = true })
            {
                tab();
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(274, open.Bounds.Width);
                Assert.InRange(open.Bounds.Height, 53, 549);
                ButtonsStandInARow(panel, 3);
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Loc.Instance.SetLanguage(Loc.English);
        }
    });

    /// <summary>The Library's cards are at least <paramref name="width"/> wide and as high as the game's card without its margins.</summary>
    private static void WholeCards(Border open, double width)
    {
        var frames = open.GetVisualDescendants().OfType<Border>().Where(b => b.Name == "Frame" && b.IsEffectivelyVisible).ToList();
        Assert.True(frames.Count >= 4);
        Assert.All(frames, f =>
        {
            Assert.InRange(f.Bounds.Width, width, width + 6);
            Assert.Equal(f.Bounds.Width * 315 / 225, f.Bounds.Height, 1.0);
        });
    }

    /// <summary>
    /// The buttons shown lie in one row, 8 between them, 44 high, each with its glyph and whole name; a click anywhere in a
    /// button is its own.
    /// </summary>
    private static void ButtonsStandInARow(BgHubPanel panel, int count)
    {
        var tabs = new[] { "LibraryTab", "StrategiesTab", "TimewarpTab" }.Select(n => panel.FindControl<ToggleButton>(n)!).Where(t => t.IsVisible).ToList();
        Assert.Equal(count, tabs.Count);
        AvaloniaSkia.Draw();
        for (var i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            var name = AutomationProperties.GetName(tab);
            Assert.Equal(44, tab.Bounds.Height);
            Assert.False(string.IsNullOrEmpty(tab.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "Glyph").Text));
            foreach (var at in new[] { new Point(1, 22), new Point(tab.Bounds.Width - 1, 22), new Point(tab.Bounds.Width / 2, 1), new Point(tab.Bounds.Width / 2, 43) })
            {
                Assert.True(tab.InputHitTest(at) is not null, $"{name}: no hit at {at}");
            }

            var right = tab.TranslatePoint(new Point(tab.Bounds.Width, 0), panel)!.Value.X;
            Assert.Equal(i + 1 < tabs.Count ? tabs[i + 1].TranslatePoint(new Point(-8, 0), panel)!.Value.X : panel.Bounds.Width, right, 1.0);
            var label = tab.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "Label");
            label.Measure(Size.Infinity);
            Assert.True(label.DesiredSize.Width <= label.Bounds.Width + 0.5, $"{name}: {label.DesiredSize.Width} > {label.Bounds.Width}");
        }
    }
}
