using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using WpfMain = Hearthpulse.App.Main.MainViewModel;
using WpfToggle = Hearthpulse.App.Main.PanelToggle;
using WpfWindow = Hearthpulse.App.Main.MainWindow;
using AvaMain = Hearthpulse.UI.Main.MainViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The live bar's overlay panel buttons: each one switches a panel's existing setting (the one Settings -> Overlay /
/// Tracker switches), both UIs list the same panels, and in WPF a button turns the settings page's switch at once.
/// </summary>
public sealed class LiveBarPanelToggleTests
{
    private static HistoryStore History() => TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));

    [Fact]
    public void Each_button_switches_only_its_own_setting_and_both_uis_list_the_same_panels()
    {
        var wpf = new WpfMain(History(), new AppSettings(), TestApp.Data);
        var ava = new AvaMain(History(), new AppSettings(), TestApp.Data);
        Assert.Equal(wpf.PanelToggles.Select(t => (t.Id, t.Icon, t.Quick)), ava.PanelToggles.Select(t => (t.Id, t.Icon, t.Quick)));
        Assert.Equal(
            [nameof(AppSettings.ShowDeckTracker), nameof(AppSettings.ShowOpponentTracker), nameof(AppSettings.ShowOpponentArchetype),
             nameof(AppSettings.ShowTurnTimer), nameof(AppSettings.ShowCounters), nameof(AppSettings.ShowCardPool)],
            wpf.QuickPanelToggles.Select(t => t.Id));
        Assert.Equal(wpf.PanelToggles.Count, wpf.PanelToggles.Select(t => t.Id).Distinct().Count());

        var toggled = new List<string>();
        wpf.PanelToggled += t => toggled.Add(t.Id);
        var bools = typeof(AppSettings).GetProperties().Where(p => p.PropertyType == typeof(bool)).ToList();
        foreach (var toggle in wpf.PanelToggles)
        {
            var property = Assert.Single(bools, p => p.Name == toggle.Id);
            // Every panel starts shown but the Graveyard and the Likely deck, new panels over the game that wait to be turned on (docs/graveyard.md,
            // docs/opponent-deck.md), and the panels that repeat what the game shows: the turn timers, the end-of-game
            // toast and the lobby list (AppSettings.OverlayDefaultsVersion); and the deck rows' draw-chance column, whose
            // chance the row's hover caption shows (version 4).
            var initial = toggle.IsOn;
            Assert.Equal(toggle.Id is not (nameof(AppSettings.ShowGraveyard) or nameof(AppSettings.ShowLikelyDeck)
                or nameof(AppSettings.ShowTurnTimer) or nameof(AppSettings.ShowGameToasts) or nameof(AppSettings.ShowLobbyPanel)
                or nameof(AppSettings.ShowDrawChance)), initial);
            var before = bools.ToDictionary(p => p.Name, p => (bool)p.GetValue(wpf.Settings)!);

            toggle.Toggle.Execute(null);
            Assert.Equal(!initial, (bool)property.GetValue(wpf.Settings)!);
            Assert.Equal(!initial, toggle.IsOn);
            Assert.All(bools.Where(p => p != property), p => Assert.Equal(before[p.Name], (bool)p.GetValue(wpf.Settings)!));

            // Setting the same state again is not a change.
            toggle.IsOn = !initial;
            toggle.IsOn = initial;
            Assert.Equal(initial, (bool)property.GetValue(wpf.Settings)!);
        }

        Assert.Equal(wpf.PanelToggles.SelectMany(t => new[] { t.Id, t.Id }), toggled);
    }

    /// <summary>English and Russian carry the same keys (LocalizationTests), so English is enough here.</summary>
    [Fact]
    public void Every_panel_has_a_name_and_a_state_tip()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = new WpfMain(History(), new AppSettings { ShowTurnTimer = true }, TestApp.Data);
        Assert.All(model.PanelToggles, t => Assert.DoesNotContain("Main.Live.", t.Name, StringComparison.Ordinal));
        Assert.Equal(model.PanelToggles.Count, model.PanelToggles.Select(t => t.Name).Distinct().Count());
        Assert.All(new[] { "Main.Live.Panels", "Main.Live.PanelsTip", "Main.Live.AllPanels" }, k => Assert.NotEqual(k, Loc.T(k)));

        var timer = model.PanelToggles.Single(t => t.Id == nameof(AppSettings.ShowTurnTimer));
        Assert.Equal("Turn timer: shown, click to hide", timer.Tip);
        timer.IsOn = false;
        Assert.Equal("Turn timer: hidden, click to show", timer.Tip);

        // The overlay off: no panel shows, so the tip says an on panel waits for it.
        model.Settings.OverlayEnabled = false;
        timer.Refresh();
        Assert.False(timer.OverlayOn);
        Assert.Equal("Turn timer: off. Click to turn on", timer.Tip);
        timer.IsOn = true;
        Assert.Equal("Turn timer: on, shows with the overlay. Click to turn off", timer.Tip);
    }

    [Fact]
    public void Wpf_panels_menu_item_turns_the_settings_page_switch_and_saves_once()
    {
        Loc.Instance.SetLanguage(Loc.English);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Check();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw new InvalidOperationException("Live bar panel buttons failed", failure);
        }
    }

    private static void Check()
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Clear();
        app.Resources.MergedDictionaries.Add(ThemeEngine.Build(ThemePalette.Resolve(ThemePalette.DefaultName, 0, 0, 1)));
        // Every quick panel on, the turn timer too (off by default since 0.16.0), so each button starts checked.
        var model = new WpfMain(History(), new AppSettings { ShowTurnTimer = true }, TestApp.Data);
        var window = new WpfWindow(model);
        var saves = 0;
        window.SettingsChanged += () => saves++;
        window.ShowPage("Settings");
        window.ShowSettingsTab("Overlay");
        var root = (FrameworkElement)window.Content;
        root.Measure(new Size(1260, 840));
        root.Arrange(new Rect(0, 0, 1260, 840));
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
        root.UpdateLayout();

        // Graphite (owner's round 10): the sidebar has no panel tiles any more, only the overlay switch and a "Panels…" link
        // whose menu lists every panel. A menu item switches the panel's setting like the tile did.
        Assert.DoesNotContain(Descendants<ToggleButton>(root), b => b.DataContext is WpfToggle && b is not CheckBox);
        var menuButton = (Button)window.FindName("PanelsMenuButton");
        Assert.True(menuButton.ActualWidth > 0);
        // The menu binds the list when it opens (a context menu takes the button's data then).
        Assert.Equal(nameof(model.PanelToggles), BindingOperations.GetBinding(menuButton.ContextMenu, ItemsControl.ItemsSourceProperty).Path.Path);
        Assert.Null(window.FindName("ArrangeButton"));
        Assert.Null(window.FindName("StreamerModeButton"));

        var timer = model.PanelToggles.Single(t => t.Id == nameof(AppSettings.ShowTurnTimer));
        var pageSwitch = Descendants<CheckBox>(root).Single(c => Equals(c.Content, Loc.T("Widgets.Turn.Setting")));
        Assert.True(pageSwitch.IsChecked);

        timer.Toggle.Execute(null);
        Assert.False(model.Settings.ShowTurnTimer);
        Assert.False(pageSwitch.IsChecked);
        Assert.Equal(1, saves);
        Assert.Equal(Loc.F("Main.Live.PanelHidden", Loc.T("Main.Live.Panel.TurnTimer")), timer.Tip);

        // The settings page changes it back: the menu follows once told.
        model.Settings.ShowTurnTimer = true;
        model.RefreshPanelToggles();
        Assert.True(timer.IsOn);

        // The overlay switched off: an on panel's tip says it waits for the overlay; it still switches.
        var overlaySwitch = (CheckBox)window.FindName("OverlaySwitch");
        overlaySwitch.IsChecked = false;
        overlaySwitch.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(Loc.F("Main.Live.PanelOnOverlayOff", Loc.T("Main.Live.Panel.TurnTimer")), timer.Tip);
        overlaySwitch.IsChecked = true;
        overlaySwitch.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(Loc.F("Main.Live.PanelShown", Loc.T("Main.Live.Panel.TurnTimer")), timer.Tip);
        window.Close();
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found)
            {
                yield return found;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }
}
