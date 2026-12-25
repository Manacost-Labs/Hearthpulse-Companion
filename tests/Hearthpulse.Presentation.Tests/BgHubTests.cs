using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Pool.Own;
using Hearthpulse.Core.Tracking;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;
using AvaOverlay = Hearthpulse.UI.Overlay.OverlayViewModel;
using PoolScenes = Hearthpulse.UI.Overlay.BgPoolScenes;
using Scenes = Hearthpulse.UI.Overlay.BgHubScenes;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Battlegrounds tab strip at the screen's top edge ("bg-hub", task 2026-12-04) in both hosts: every tab folded by
/// default, a tab opening its panel and folding it again, one open at a time, the open tab kept in the settings, and the
/// Timewarped cards' tab only while the mode has them.
/// </summary>
public sealed class BgHubTests : IDisposable
{
    public BgHubTests() => Loc.Instance.SetLanguage(Loc.English);

    public void Dispose() => Loc.Instance.SetLanguage(Loc.English);

    private static dynamic Model(bool wpf, Action onSave)
    {
        if (wpf)
        {
            var model = new WpfOverlay();
            model.BgHubChanged += onSave;
            return model;
        }

        var ava = new AvaOverlay();
        ava.BgHubChanged += onSave;
        return ava;
    }

    private static void Show(dynamic model, LiveSnapshot snapshot, AppSettings settings) =>
        model.Update(snapshot, BgLobbyPanelTests.SeasonCards(), settings, null);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Tabs_start_folded_open_one_at_a_time_and_fold_again_on_a_second_click(bool wpf)
    {
        var saves = 0;
        var model = Model(wpf, () => saves++);
        var settings = new AppSettings();
        var lobby = Scenes.Lobby(BgLobbyPanelTests.SeasonCards(), mmr: false);
        Show(model, lobby, settings);
        Assert.True((bool)model.ShowBgHub);
        Assert.False((bool)model.HubOpen);
        Assert.Equal((false, false, false), ((bool)model.HubOnLibrary, (bool)model.HubOnStrategies, (bool)model.HubOnTimewarp));

        model.HubOnLibrary = true;
        Assert.True((bool)model.HubOpen);
        Assert.Equal(AvaOverlay.HubLibrary, settings.BgHubTab);
        // The Library opens on the player's tavern tier.
        Assert.Equal([4], (IEnumerable<int>)model.SelectedTiers);

        // Another tab takes its place.
        model.HubOnStrategies = true;
        Assert.Equal((false, true), ((bool)model.HubOnLibrary, (bool)model.HubOnStrategies));
        Assert.Equal(AvaOverlay.HubStrategies, settings.BgHubTab);

        // The open tab again folds it; a folded tab turned off changes nothing.
        model.HubOnStrategies = false;
        Assert.False((bool)model.HubOpen);
        Assert.Equal(string.Empty, settings.BgHubTab);
        model.HubOnLibrary = false;
        Assert.Equal(3, saves);

        // The next snapshot keeps the choice.
        model.HubOnLibrary = true;
        Show(model, lobby, settings);
        Assert.True((bool)model.HubOnLibrary);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_timewarped_cards_tab_shows_and_opens_only_while_the_mode_has_them(bool wpf)
    {
        var model = Model(wpf, () => { });
        var settings = new AppSettings { BgHubTab = AvaOverlay.HubTimewarp };
        var cards = BgLobbyPanelTests.SeasonCards();
        Show(model, Scenes.Lobby(cards, mmr: false), settings);
        Assert.False((bool)model.ShowTimewarpPool);
        Assert.False((bool)model.HubOnTimewarp);
        Assert.False((bool)model.HubOpen);

        var timewarp = Hearthpulse.UI.Overlay.BgPoolScenes.Timewarp(cards, OwnStatsState.Ok);
        Show(model, Scenes.Lobby(cards, mmr: false, timewarp: timewarp), settings);
        Assert.True((bool)model.ShowTimewarpPool);
        Assert.True((bool)model.HubOnTimewarp && (bool)model.HubOpen);

        // Without the setting the tab goes, and with it the open panel; the kept choice stays for the next game.
        settings.ShowTimewarpPool = false;
        Show(model, Scenes.Lobby(cards, mmr: false, timewarp: timewarp), settings);
        Assert.False((bool)model.HubOnTimewarp || (bool)model.HubOpen);
        Assert.Equal(AvaOverlay.HubTimewarp, settings.BgHubTab);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_open_tab_survives_a_restart_and_the_strip_hides_with_its_setting(bool wpf)
    {
        var model = Model(wpf, () => { });
        // Loaded as the app loads them: an up-to-date file is not migrated again on the next start.
        var settings = AppSettings.FromJson("{}");
        var lobby = Scenes.Lobby(BgLobbyPanelTests.SeasonCards(), mmr: false);
        Show(model, lobby, settings);
        model.HubOnStrategies = true;

        var restarted = AppSettings.FromJson(settings.ToJson());
        var fresh = Model(wpf, () => { });
        Show(fresh, lobby, restarted);
        Assert.True((bool)fresh.HubOnStrategies);

        restarted.ShowBgHub = false;
        Show(fresh, lobby, restarted);
        Assert.False((bool)fresh.ShowBgHub);

        // The hero pick shows no strip.
        restarted.ShowBgHub = true;
        Show(fresh, lobby with { Battlegrounds = lobby.Battlegrounds! with { IsHeroSelection = true } }, restarted);
        Assert.False((bool)fresh.ShowBgHub);
    }

    /// <summary>
    /// The hub in WPF with the Timewarped button on, in Russian and English: the row of three buttons, then the open tab's
    /// panel under it. The Library is 265 wide beside a 16:9 table with a long list scrolling inside, its cards whole and two
    /// in a line; on 4:3 it is narrower and ends above the End Turn button. The Strategies slot is 246 wide and the
    /// Timewarped tab's rows stay inside the panel.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Wpf_hub_opens_each_tabs_panel_under_its_buttons(bool russian) => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(russian ? Loc.Russian : Loc.English);
        var cards = BgLobbyPanelTests.SeasonCards();
        var settings = new AppSettings();
        var model = new WpfOverlay();
        model.ArrangeLeaderboard(1920, 1080, settings);
        model.Update(Scenes.Lobby(cards, mmr: false, timewarp: PoolScenes.Timewarp(cards, OwnStatsState.Ok)), cards, settings, null);
        var panel = new BgHubPanel { DataContext = model };
        Settle(panel);
        var open = (FrameworkElement)panel.FindName("OpenPanel");
        Assert.Equal(Visibility.Collapsed, open.Visibility);
        ButtonsStandInARow(panel, 3);

        // The third button is "Хроно" in Russian, its full name in the tooltip and to UI Automation (QA P2, Q5).
        var timewarpTab = (ToggleButton)panel.FindName("TimewarpTab");
        Assert.Equal(russian ? ("Хроно", "Хрономальные") : ("Timewarped", "Timewarped"), ((string)timewarpTab.Content, AutomationProperties.GetName(timewarpTab)));
        Assert.Equal(AutomationProperties.GetName(timewarpTab), timewarpTab.ToolTip);

        model.SelectTier.Execute(3);
        model.ShowHubTier.Execute(1);
        model.ShowHubTier.Execute(2);
        Settle(panel);
        Assert.Equal(265, open.ActualWidth);
        Assert.InRange(open.ActualHeight, 700, 980);
        // 10 under the buttons, at the same right edge.
        Assert.Equal(new Point(panel.ActualWidth, 54), open.TranslatePoint(new Point(open.ActualWidth, 0), panel));
        var list = Descendants<ScrollViewer>((DependencyObject)panel.FindName("LibraryList")).First();
        Assert.True(list.ExtentHeight > list.ViewportHeight, $"{list.ExtentHeight} <= {list.ViewportHeight}");
        // Virtualized: fewer lines built than the list holds (review of P2, m7).
        var built = Descendants<VirtualizingStackPanel>(list).Single().Children.Count;
        Assert.InRange(built, 1, model.BrowserLines.Count - 1);
        Inside(open, open);
        WholeCards(list, 114);

        // 4:3: over the table's edge, so narrower and down to the End Turn button.
        model.ArrangeLeaderboard(1440, 1080, settings);
        Settle(panel);
        Assert.Equal((212d, 384d), (open.ActualWidth, open.ActualHeight));
        WholeCards(list, 92);
        model.ArrangeLeaderboard(1920, 1080, settings);

        model.HubOnStrategies = true;
        Settle(panel);
        var strategies = (FrameworkElement)panel.FindName("StrategiesHost");
        // 274 less the panel's 2 px borders and the slot's 12 px margins.
        Assert.Equal(246, strategies.ActualWidth);
        Assert.InRange(strategies.ActualHeight, 1, 524);
        Inside(open, strategies);

        // A strategy's page in the same slot.
        model.OpenStrategy.Execute(model.StrategyGroups[0].Rows[0].Id);
        Settle(panel);
        Assert.Equal(246, strategies.ActualWidth);
        Assert.InRange(strategies.ActualHeight, 1, 524);
        Inside(open, strategies);

        model.HubOnTimewarp = true;
        Settle(panel);
        Assert.Equal(274, open.ActualWidth);
        Assert.InRange(open.ActualHeight, 53, 549);
        Inside(open, (FrameworkElement)panel.FindName("TimewarpHost"));
        ButtonsStandInARow(panel, 3);
    });

    /// <summary>
    /// AC11 in WPF: the shields and the tribes' heads are toggles an agent finds by name ("Tier 3", "Demons"; Russian "Уровень 3",
    /// "Демоны") and toggles through UI Automation; a click on the only tier on show leaves it checked.
    /// </summary>
    [Fact]
    public void Wpf_shields_and_heads_toggle_by_name_and_the_last_tier_stays_checked() => WpfThread.RunThemed(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var cards = BgLobbyPanelTests.SeasonCards();
        var settings = new AppSettings { BgHubTab = WpfOverlay.HubLibrary };
        var model = new WpfOverlay();
        model.Update(Scenes.Lobby(cards, mmr: false), cards, settings, null);
        var panel = new BgHubPanel { DataContext = model };
        Settle(panel);
        Assert.Equal(new[] { 4 }, model.SelectedTiers);

        var tier3 = Toggle(panel, "Tier 3");
        Assert.Equal(ToggleState.Off, tier3.ToggleState);
        tier3.Toggle();
        Settle(panel);
        Assert.Equal(new[] { 3, 4 }, model.SelectedTiers);
        Assert.Equal(ToggleState.On, Toggle(panel, "Tier 3").ToggleState);

        Toggle(panel, "Demons").Toggle();
        Settle(panel);
        Assert.Equal(new[] { "DEMON" }, model.SelectedTribes);
        Assert.Equal(ToggleState.On, Toggle(panel, "Demons").ToggleState);
        Assert.Equal(ToggleState.Off, Toggle(panel, "Murlocs").ToggleState);

        // A click on the only tier on show changes nothing, the shield stays checked.
        model.SelectTier.Execute(4);
        Settle(panel);
        var shield = Named(panel, "Tier 4");
        typeof(ToggleButton).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(shield, null);
        Settle(panel);
        Assert.Equal(new[] { 4 }, model.SelectedTiers);
        Assert.True(Named(panel, "Tier 4").IsChecked);

        Loc.Instance.SetLanguage(Loc.Russian);
        model.Update(Scenes.Lobby(cards, mmr: false), cards, settings, null);
        Settle(panel);
        Assert.Equal(ToggleState.On, Toggle(panel, "Уровень 4").ToggleState);
        Assert.Equal(ToggleState.On, Toggle(panel, "Демоны").ToggleState);
    });

    private static ChoiceToggle Named(DependencyObject root, string name) =>
        Descendants<ChoiceToggle>(root).Single(t => AutomationProperties.GetName(t) == name);

    private static IToggleProvider Toggle(DependencyObject root, string name) =>
        (IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(Named(root, name)).GetPattern(PatternInterface.Toggle);

    /// <summary>
    /// The buttons shown lie in one row, 8 between them, 44 high, each with its glyph and whole name; a click anywhere in a
    /// button is its own.
    /// </summary>
    private static void ButtonsStandInARow(FrameworkElement panel, int count)
    {
        var tabs = new[] { "LibraryTab", "StrategiesTab", "TimewarpTab" }.Select(n => (FrameworkElement)panel.FindName(n)).Where(t => t.Visibility == Visibility.Visible).ToList();
        Assert.Equal(count, tabs.Count);
        for (var i = 0; i < tabs.Count; i++)
        {
            var tab = tabs[i];
            var name = AutomationProperties.GetName(tab);
            Assert.Equal(44, tab.ActualHeight);
            var label = Descendants<TextBlock>(tab).Single(t => t.Name == "Label");
            label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(label.DesiredSize.Width <= label.ActualWidth + 0.5, $"{name}: {label.DesiredSize.Width} > {label.ActualWidth}");
            Assert.NotEmpty(Descendants<TextBlock>(tab).Single(t => t.Name == "Glyph").Text);
            foreach (var at in new[] { new Point(1, 22), new Point(tab.ActualWidth - 1, 22), new Point(tab.ActualWidth / 2, 1), new Point(tab.ActualWidth / 2, 43) })
            {
                Assert.True(VisualTreeHelper.HitTest(tab, at) is not null, $"{name}: no hit at {at}");
            }

            var right = tab.TranslatePoint(new Point(tab.ActualWidth, 0), panel);
            Assert.Equal(i + 1 < tabs.Count ? tabs[i + 1].TranslatePoint(new Point(-8, 0), panel) : new Point(panel.ActualWidth, 0), right);
        }
    }

    /// <summary>The Library's cards are at least <paramref name="width"/> wide and as high as the game's card without its margins.</summary>
    private static void WholeCards(DependencyObject list, double width)
    {
        var frames = Descendants<Border>(list).Where(b => b.Name == "Frame" && b.ActualWidth > 0).ToList();
        Assert.True(frames.Count >= 4);
        Assert.All(frames, f =>
        {
            Assert.InRange(f.ActualWidth, width, width + 6);
            Assert.Equal(f.ActualWidth * 315 / 225, f.ActualHeight, 0.6);
        });
    }

    /// <summary>Without the Timewarped cards the row has two buttons.</summary>
    [Fact]
    public void Wpf_the_timewarped_button_comes_with_its_cards() => WpfThread.RunThemed(() =>
    {
        var cards = BgLobbyPanelTests.SeasonCards();
        var model = new WpfOverlay();
        model.Update(Scenes.Lobby(cards, mmr: false), cards, new AppSettings(), null);
        var panel = new BgHubPanel { DataContext = model };
        Settle(panel);
        ButtonsStandInARow(panel, 2);
    });

    /// <summary>
    /// Every shown text, icon and button under <paramref name="root"/> ends at the tab's content edge: the panel's right
    /// border (2) and the tab's padding (at least 10, with the scroll bar in it) stay clear.
    /// </summary>
    private static void Inside(FrameworkElement card, FrameworkElement root)
    {
        var shown = Descendants<FrameworkElement>(root).Where(e => e is TextBlock or BgIcon or ButtonBase && Shown(e, root)).ToList();
        Assert.NotEmpty(shown);
        foreach (var e in shown)
        {
            var right = e.TranslatePoint(new Point(e.ActualWidth, 0), card).X;
            Assert.True(right <= card.ActualWidth - 12 + 0.5, $"{e.GetType().Name} {(e as TextBlock)?.Text} ends at {right}");
        }
    }

    /// <summary>Shown in <paramref name="root"/>: neither the element nor a parent up to it is hidden (the panel has no window).</summary>
    private static bool Shown(DependencyObject element, DependencyObject root)
    {
        for (var e = element; e is not null && !ReferenceEquals(e, root); e = VisualTreeHelper.GetParent(e))
        {
            if (e is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Lets the bindings attach and lays the panel out as the overlay does, at its own size.</summary>
    private static void Settle(FrameworkElement panel)
    {
        for (var i = 0; i < 2; i++)
        {
            panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            panel.Arrange(new Rect(panel.DesiredSize));
            var frame = new DispatcherFrame();
            _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
            panel.UpdateLayout();
        }
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }
}
