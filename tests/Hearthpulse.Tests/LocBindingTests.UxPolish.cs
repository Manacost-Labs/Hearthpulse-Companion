using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// The usability pass (TASK-2026-10-29-ux-polish) in the Avalonia views: what was hidden in tips or easy to hit by
/// mistake. Styles, templates and bindings only: the window is not shown, so nothing measures text (no fonts here).
/// </summary>
public sealed partial class LocBindingTests
{
    [Fact]
    public void Busy_line_sits_in_the_banner_and_its_tip_carries_the_whole_message() => Headless.Run(() => WithMainView((view, model) =>
    {
        // Shown, so the banners take their template and join the view's grid that shares the line (PageBanner.Busy).
        ((Window)view.Parent!).Show();
        model.Busy = Loc.T("Host.Busy.GameNotFound");
        Dispatcher.UIThread.RunJobs();

        // Home opens with its stage and no banner: there the line is the top bar's.
        Assert.True(view.FindControl<DockPanel>("BusyLine")!.IsVisible);

        // A page with a hero banner: the line is the banner's muted line under its subtitle, the top bar's is hidden.
        view.ShowPage("Achievements");
        PageRowsPanelAvaloniaTests.Settle((Window)view.Parent!);
        Assert.False(view.FindControl<DockPanel>("BusyLine")!.IsVisible);
        var banner = view.GetLogicalDescendants().OfType<Hearthpulse.UI.Controls.PageBanner>().Single(b => b.Bounds.Width > 0);
        var line = banner.GetVisualDescendants().OfType<DockPanel>().Single(d => d.Name == "PART_Busy");
        Assert.True(line.IsVisible);
        var shown = line.Children.OfType<TextBlock>().Last();
        Assert.Equal(model.Busy, shown.Text);
        Assert.Equal(Avalonia.Media.TextTrimming.CharacterEllipsis, shown.TextTrimming);

        var tip = Assert.IsType<StackPanel>(ToolTip.GetTip(line));
        // A tooltip takes its owner's data context (the banner) when it opens; unopened it is handed over here.
        tip.DataContext ??= line.DataContext;
        Dispatcher.UIThread.RunJobs();
        var texts = tip.Children.OfType<TextBlock>().ToList();
        Assert.Equal(model.Busy, texts[0].Text);
        Assert.Equal(Avalonia.Media.TextWrapping.Wrap, texts[0].TextWrapping);
        Assert.Equal(Loc.T("Main.Busy.Tip"), texts[1].Text);

        // These open with their stage and filters: the line is the top bar's there too.
        foreach (var page in new[] { "Battlegrounds", "Standard", "Wild", "History" })
        {
            view.ShowPage(page);
            Dispatcher.UIThread.RunJobs();
            Assert.True(view.FindControl<DockPanel>("BusyLine")!.IsVisible, page);
        }

        model.Busy = string.Empty;
        Dispatcher.UIThread.RunJobs();
        Assert.False(line.IsVisible);
        Assert.False(view.FindControl<DockPanel>("BusyLine")!.IsVisible);
    }));

    [Fact]
    public void Settings_cards_say_what_they_are_for_and_the_replay_rule_is_a_visible_line() => Headless.Run(() => WithMainView((view, _) =>
    {
        // The same notes, in the same order, as the WPF settings page (UxPolishContractTests); the leaderboard
        // calibration has its cross-platform wording here.
        string[] cards =
        [
            "Settings.App.Note", "Settings.Shortcuts.Note",
            "Settings.Gallery.Hint", "Settings.Accent.Note", "Settings.Shape.Note", "Settings.Background.Note",
            "Settings.Overlay.Note", "Settings.Tracker.Note", "Settings.Overlay.BattlegroundsNote", "Overlay.Move.SettingsWindows",
            "Settings.Leaderboard.CaptionCrossPlatform",
            "Settings.Counters.Note", "Settings.Mulligan.Note",
            "Stream.Mode.Note", "Twitch.Note", "Stream.Windows.Note",
            "Settings.Account.Note", "Settings.Account.GamesNote", "Settings.Account.ReplaysNote", "Settings.Account.LimitsNote", "Settings.Account.CrashNote",
            "Settings.Data.SharingNote", "Settings.Data.FolderNote", "Settings.Data.ClientNote",
            "Source.Health.Caption", "Settings.Replay3D.Caption", "Settings.File.Caption", "Migration.Settings.Note",
            "Settings.About.UpdatesNote", "Settings.About.LegalNote", "Report.Card.Text",
        ];
        var notes = view.FindControl<ScrollViewer>("PageSettings")!.GetLogicalDescendants().OfType<TextBlock>()
            .Where(t => t.Classes.Contains("cardNote")).ToList();
        Assert.Equal(cards.Select(Loc.T), notes.Select(t => t.Text));

        var rule = Named<TextBlock>(view, "ReplayLimitNote")!;
        Assert.True(rule.IsVisible);
        Assert.Equal(Loc.T("Match.Settings.ReplayLimit"), rule.Text);
        Assert.Equal(Avalonia.Media.TextWrapping.Wrap, rule.TextWrapping);
        // The data folder path above it no longer hides the rule in its tip.
        var folder = Assert.IsType<TextBlock>(((Panel)rule.Parent!).Children[((Panel)rule.Parent!).Children.IndexOf(rule) - 1]);
        Assert.Null(ToolTip.GetTip(folder));
    }));

    [Fact]
    public void Counter_cross_sits_on_the_capsules_corner_and_leaves_the_art_to_open_the_card() => Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/"))
        {
            Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml"),
        };
        var app = Application.Current!;
        app.Styles.Add(theme);
        try
        {
            var template = Assert.IsAssignableFrom<IDataTemplate>(new Hearthpulse.UI.Overlay.CounterTokens().FindResource("CounterTokenTemplate"));
            var row = template.Build(null)!;
            var hide = Assert.Single(row.GetLogicalDescendants().OfType<Button>(), b => b.Classes.Contains("hideCounter"));
            Assert.Equal((Avalonia.Layout.HorizontalAlignment.Right, Avalonia.Layout.VerticalAlignment.Top), (hide.HorizontalAlignment, hide.VerticalAlignment));
            // The narrowest token (one digit) is over 80 wide: the cross on its right corner stays clear of the art, 52 wide.
            Assert.Equal(18, hide.Width);
        }
        finally
        {
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>Both counter crosses name the real place the counter comes back from, the Counters tab, in each language.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ru")]
    public void Counter_hide_tips_name_the_counters_tab(string language)
    {
        var table = Loc.Table(language);
        foreach (var key in new[] { "Overlay.Counter.HideTip" })
        {
            Assert.EndsWith(" → " + table["Settings.Tab.Tracker"] + ")", table[key], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Leaderboard_calibration_shows_each_sliders_value() => Headless.Run(() => WithMainView((view, _) =>
    {
        foreach (var name in new[] { "LeaderboardTopSlider", "LeaderboardSlotSlider", "LeaderboardWidthSlider" })
        {
            var slider = Named<Slider>(view, name);
            slider.Value = 0.08;
            Dispatcher.UIThread.RunJobs();
            var value = ((Grid)slider.Parent!).Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 2);
            Assert.Equal(0.08.ToString("P0", System.Globalization.CultureInfo.CurrentCulture), value.Text);
        }
    }));

    /// <summary>
    /// G-1: the deck tracker's switches are the first card of the Overlay tab's panels and no tab points to the other one;
    /// the search finds each of them on the Overlay tab. An off overlay says so on the Overlay and Counters tabs at full
    /// contrast.
    /// </summary>
    [Fact]
    public void Deck_tracker_switches_lead_the_overlay_card_and_an_off_overlay_says_so_at_full_contrast() => Headless.Run(() => WithMainView((view, model) =>
    {
        view.ShowSettingsTab("Overlay");
        Dispatcher.UIThread.RunJobs();
        var tracker = Named<StackPanel>(view, "TrackerPanelSwitches")!;
        var groups = new[] { Named<StackPanel>(view, "OverlayPanelSwitches")! };
        Assert.Same(groups[0].Children[0], tracker.Parent);
        Assert.Contains(view.SettingsOverlay, tracker.GetLogicalAncestors());
        Assert.DoesNotContain(view.GetLogicalDescendants().OfType<Control>(), c => c.Name is "OpenTrackerTab" or "OpenOverlayTab");
        Assert.Equal(Loc.T("Settings.Tab.Tracker"), view.SettingsTabTracker.Content);
        string[] moved = ["Settings.Tracker.Title", "Settings.Tracker.Deck", "Settings.Tracker.DrawChance", "Settings.Tracker.Opponent", "Settings.Tracker.CardPool",
            "Settings.Tracker.CardPoolDiscover", "Arena.Settings.Show", "Settings.Tracker.Summary"];
        foreach (var label in moved.Select(Loc.T))
        {
            model.SettingsQuery = label;
            Assert.Equal("Overlay", Assert.Single(model.SettingsHits, h => h.Label == label).Tab);
        }

        // The hover row is there only where game memory is read (Windows).
        model.SettingsQuery = Loc.T("Settings.Tracker.CardPoolHover");
        Assert.Equal(Core.Memory.HearthstoneMemory.IsSupported ? new[] { "Overlay" } : [],
            model.SettingsHits.Where(h => h.Label == Loc.T("Settings.Tracker.CardPoolHover")).Select(h => h.Tab));
        model.SettingsQuery = Loc.T("Settings.Counters.Show");
        var counters = Assert.Single(model.SettingsHits, h => h.Label == Loc.T("Settings.Counters.Show"));
        Assert.Equal(("Tracker", Loc.T("Settings.Tab.Tracker")), (counters.Tab, counters.TabTitle));
        model.SettingsQuery = string.Empty;
        Dispatcher.UIThread.RunJobs();

        var master = Named<CheckBox>(view, "OverlaySetting")!;
        var banners = new[] { Named<Border>(view, "OverlayOffBanner")!, Named<Border>(view, "TrackerOverlayOffBanner")! };
        Assert.Contains(view.SettingsTracker, banners[1].GetLogicalAncestors());
        var note = Named<TextBlock>(view, "OverlayOffNote")!;
        var switches = groups.SelectMany(g => g.GetLogicalDescendants().OfType<CheckBox>()).ToList();
        // A card for the deck tracker and one for Battlegrounds; the rare Constructed panels in groups under the first one's
        // disclosure, the rare Battlegrounds panels under the second one's.
        string[] cards = ["Settings.Tracker.Title", "Settings.Overlay.Battlegrounds"];
        Assert.Equal(cards.Select(Loc.T), groups[0].GetLogicalDescendants().OfType<Hearthpulse.UI.Controls.Ornament>().Select(o => o.Text));
        var headings = groups[0].GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("settingGroup")).ToList();
        string[] sections = ["Widgets.Settings.Section", "Settings.Overlay.Constructed"];
        Assert.Equal(sections.Select(Loc.T), headings.Select(h => h.Text));
        Assert.Equal(Loc.T("Settings.Overlay.BgPanels"), Named<Avalonia.Controls.Primitives.ToggleButton>(view, "BgPanelsToggle")!.Content);
        Assert.All(banners, b => Assert.False(b.IsVisible));
        Assert.All(headings, h => Assert.Equal(1, Opacity(h, groups[0].Parent!)));

        master.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        // "Off" is said by a banner in the accent container colours on both tabs, as the setup warning on Home.
        Assert.All(banners, b => Assert.True(b.IsVisible));
        Assert.True(view.TryFindResource("AccentContainer", out var container));
        Assert.True(view.TryFindResource("OnAccentContainer", out var onContainer));
        Assert.All(banners, b => Assert.Same(container, b.Background));
        Assert.Same(banners[0], note.GetLogicalAncestors().OfType<Border>().First());
        Assert.Equal(Loc.T("Settings.Overlay.OffNote"), note.Text);
        Assert.Equal(Avalonia.Media.TextWrapping.Wrap, note.TextWrapping);
        Assert.Same(onContainer, note.Foreground);
        Assert.Equal(Loc.T("Settings.Overlay.OffNote"), banners[1].GetLogicalDescendants().OfType<TextBlock>().Last().Text);
        // Nothing dims: the headings and the switches keep their theme contrast, and the switches still work.
        Assert.All(headings, h => Assert.Equal(1, Opacity(h, groups[0].Parent!)));
        Assert.All(groups, g => Assert.All(g.GetLogicalDescendants().OfType<CheckBox>(), c => Assert.Equal(1, Opacity(c, g.Parent!))));
        Assert.All(switches, c => Assert.True(c.IsEnabled));

        master.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.All(banners, b => Assert.False(b.IsVisible));
        Assert.All(headings, h => Assert.Equal(1, Opacity(h, groups[0].Parent!)));

        // The sidebar's panels link stays at full contrast and enabled whatever the overlay switch says.
        var panels = view.FindControl<Button>("PanelsMenuButton")!;
        view.FindControl<CheckBox>("OverlaySwitch")!.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(1, panels.Opacity);
        Assert.True(panels.IsEnabled);

        // The opacity a control is drawn with, up to its card.
        static double Opacity(Control control, Avalonia.LogicalTree.ILogical card)
        {
            var opacity = 1.0;
            for (Avalonia.LogicalTree.ILogical? e = control; e is not null && !ReferenceEquals(e, card); e = e.LogicalParent)
            {
                opacity *= (e as Visual)?.Opacity ?? 1;
            }

            return opacity;
        }
    }));

    [Fact]
    public void Settings_list_the_global_shortcuts_the_host_registered_and_the_live_bar_names_the_working_ones() => Headless.Run(() =>
    {
        try
        {
            // No desktop registration (a Wayland session, a missing library): only the app's own shortcuts are listed.
            GlobalShortcuts.Report([]);
            WithMainView((view, _) =>
            {
                var card = Named<Border>(view, "ShortcutsCard")!;
                Assert.Same(view.FindControl<UserControl>("SettingsGeneral")!.Content, card.Parent);
                var rows = card.GetLogicalDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains("settingLabel")).ToList();
                Assert.Equal(new[] { "Pages", "Back", "Hide", "Layout", "Refresh" }.Select(r => Loc.T("Settings.Shortcuts." + r)), rows.Select(r => r.Text));
                Assert.All(new[] { "ShortcutHideRow", "ShortcutLayoutRow", "ShortcutRefreshRow" }, n => Assert.False(Named<Grid>(view, n)!.IsVisible));
                Assert.Equal(Loc.T("Main.Live.OverlayTipShort"), ToolTip.GetTip(view.FindControl<CheckBox>("OverlaySwitch")!));
            });

            // Ctrl+Shift+H registered, Ctrl+Shift+L held by another app; Ctrl+Shift+R not wired.
            GlobalShortcuts.Report([("hide", false), ("layout", true)]);
            WithMainView((view, _) =>
            {
                Assert.True(Named<Grid>(view, "ShortcutHideRow")!.IsVisible);
                Assert.False(Named<TextBlock>(view, "ShortcutHideTaken")!.IsVisible);
                Assert.True(Named<Grid>(view, "ShortcutLayoutRow")!.IsVisible);
                var taken = Named<TextBlock>(view, "ShortcutLayoutTaken")!;
                Assert.True(taken.IsVisible);
                Assert.Equal(Loc.T("Settings.Shortcuts.Taken"), taken.Text);
                Assert.False(Named<Grid>(view, "ShortcutRefreshRow")!.IsVisible);
                Assert.Equal(Loc.T("Main.Live.OverlayTip"), ToolTip.GetTip(view.FindControl<CheckBox>("OverlaySwitch")!));
            });
        }
        finally
        {
            GlobalShortcuts.Report([]);
        }
    });

    /// <summary>The overlay switch's tips no longer present Ctrl+Shift+H as its own shortcut; the tray names Ctrl+Shift+R.</summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ru")]
    public void Shortcut_texts_say_what_each_combination_does(string language)
    {
        var table = Loc.Table(language);
        Assert.Contains("Ctrl+Shift+R", table["Host.Tray.HardRefresh"], StringComparison.Ordinal);
        // The old wording made Ctrl+Shift+H the switch's own shortcut; now it says the key only hides the overlay for a while.
        var forAWhile = language == "en"
            ? new Dictionary<string, string> { ["Main.Live.OverlayTip"] = "for a while", ["Settings.Overlay.EnabledTip"] = "for a while", ["Settings.Overlay.EnabledTipWindows"] = "for a while" }
            : new Dictionary<string, string> { ["Main.Live.OverlayTip"] = "временно", ["Settings.Overlay.EnabledTip"] = "на время", ["Settings.Overlay.EnabledTipWindows"] = "на время" };
        foreach (var (key, phrase) in forAWhile)
        {
            Assert.Contains("Ctrl+Shift+H", table[key], StringComparison.Ordinal);
            Assert.Contains(phrase, table[key], StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Getting_started_says_what_is_ready_and_its_buttons_run_the_existing_actions()
    {
        var model = new MainViewModel(TestHistory.At(Path.Combine(AppPaths.Root, $"hp-ux-polish-{Guid.NewGuid():N}.db")), new AppSettings(), TestDataFolder.App);
        await model.RefreshAsync();
        Assert.True(model.ShowGettingStarted);
        Headless.Run(() => WithMainView((view, _) =>
        {
            var card = Named<StackPanel>(view, "GettingStartedCard");
            Assert.True(card.IsVisible);
            Assert.True(Named<Control>(view, "StageWelcome").IsVisible);
            Assert.False(Named<Control>(view, "StageGame").IsVisible);

            // The logs are not configured, then not found: with no install folder nothing reads as missing, yet they are not ready.
            foreach (var waiting in new[] { LiveSnapshot.Empty with { LogConfigMissing = ["Power"] }, LiveSnapshot.Empty })
            {
                model.Apply(waiting);
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(Loc.T("Main.Home.Ready.NoLogs"), Lines(card));
                Assert.Contains(Loc.T("Main.Home.Ready.TitleSoon"), Lines(card));
                Assert.DoesNotContain(Loc.T("Main.Home.Ready.Logs"), Lines(card));
            }

            model.Apply(LiveSnapshot.Empty with { HearthstoneRunning = true });
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(Loc.T("Main.Home.Ready.Logs"), Lines(card));
            Assert.Contains(Loc.T("Main.Home.Ready.Title"), Lines(card));
            Assert.DoesNotContain(Loc.T("Main.Home.Ready.NoLogs"), Lines(card));

            var imports = 0;
            var arranges = 0;
            view.ReimportRequested += () => imports++;
            view.ArrangeOverlayRequested += () => arranges++;
            Named<Button>(view, "GettingStartedImport").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Named<Button>(view, "GettingStartedArrange").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            Assert.Equal((1, 1), (imports, arranges));
        }, model: model));

        static List<string?> Lines(StackPanel card) => card.GetLogicalDescendants().OfType<TextBlock>()
            .Where(t => t.IsVisible && t.GetLogicalAncestors().TakeWhile(a => a != card).OfType<Control>().All(a => a.IsVisible)).Select(t => t.Text).ToList();
    }

    /// <summary>
    /// The status line's tip carries the whole live line, never trimmed (it used to be the status card's one trimmed
    /// line; Graphite round 10 moved it into the tip): the title, the detail wrapped, "deck not recognised" at its end.
    /// The lamp is what the tip says of it: amber while Hearthstone only runs, green once Hearthpulse reads the game.
    /// </summary>
    [Fact]
    public void Status_dot_tip_carries_the_whole_live_line() => Headless.Run(() => WithMainView((view, model) =>
    {
        var running = LiveSnapshot.Empty with
        {
            Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED",
            Constructed = new ConstructedView(5, null, false, "HERO_08", "MAGE", "HERO_01", "WARRIOR", null, [], 30, 4, [], [], 0, 0, 0, null, null),
        };
        model.Apply(running);
        Dispatcher.UIThread.RunJobs();
        var dot = view.FindControl<Avalonia.Controls.Shapes.Ellipse>("StatusDot")!;
        var row = view.FindControl<Grid>("StatusRow")!;
        var tip = Assert.IsType<StackPanel>(ToolTip.GetTip(row));
        var line = view.FindControl<TextBlock>("LiveDetailLine")!;
        Assert.Same(tip, line.Parent);
        tip.DataContext = model;
        Dispatcher.UIThread.RunJobs();
        Assert.EndsWith(Loc.T("Main.Live.DeckUnknown"), model.LiveDetail);
        Assert.Equal(model.LiveDetail, line.Text);
        Assert.Equal(Avalonia.Media.TextWrapping.Wrap, line.TextWrapping);
        Assert.Equal(model.LiveTitle, Assert.IsType<TextBlock>(tip.Children[0]).Text);
        Assert.Equal(model.LiveTitle, Avalonia.Automation.AutomationProperties.GetName(row));
        Assert.Equal(model.LiveDetail, Avalonia.Automation.AutomationProperties.GetHelpText(row));
        Assert.True(row.Focusable);
        var words = view.FindControl<TextBlock>("StatusLine")!;
        Assert.Same(ThemeBrushes.Get("InfoCaution"), dot.Fill);
        Assert.Equal(Loc.T("Main.Live.HsRunning"), words.Text);

        model.Apply(running with { MemoryAttached = true });
        Dispatcher.UIThread.RunJobs();
        Assert.Same(ThemeBrushes.Get("Positive"), dot.Fill);
        Assert.Equal(Loc.T("Main.Status.Attached"), words.Text);
    }));

    /// <summary>
    /// No bar floats over the pages (the owner's pick B, 2026-11-05). Graphite (owner's round 10): no status card, no
    /// overlay card, no panel tiles, arrange or streamer buttons; the sidebar's foot holds the overlay switch with the
    /// panels menu beside it, the game's status as a lamp with its words, and the Feedback row, under a 1 px rule.
    /// Compact keeps the bare switch, the lamp, the menu and Feedback's icon; the words go.
    /// </summary>
    [Fact]
    public void Status_dot_and_overlay_foot_live_in_the_sidebar_and_shrink_in_compact() => Headless.Run(() => WithMainView((view, model) =>
    {
        Assert.Null(view.FindControl<Border>("LiveBar"));
        var sidebar = view.FindControl<RadioButton>("NavSettings")!.FindLogicalAncestorOfType<DockPanel>();
        string[] names = ["StatusDot", "StatusLine", "OverlayFoot", "OverlaySwitch", "PanelsMenuButton", "FeedbackButton"];
        Assert.All(names, n => Assert.Same(sidebar, view.FindControl<Control>(n)!.FindLogicalAncestorOfType<DockPanel>()));
        Assert.All(["StatusCard", "OverlayCard", "QuickPanels", "ArrangeButton", "StreamerModeButton"], n => Assert.Null(view.FindControl<Control>(n)));
        var foot = view.FindControl<Border>("OverlayFoot")!;
        Assert.Equal(new Thickness(0, 1, 0, 0), foot.BorderThickness);
        Assert.Null(foot.Background);
        var words = view.FindControl<TextBlock>("StatusLine")!;
        Assert.Equal(model.MemoryStatus, words.Text);
        Assert.Equal(Loc.T("Main.Live.WaitingHs"), words.Text);
        var feedback = view.FindControl<Button>("FeedbackButton")!;
        Assert.Equal(Loc.T("Feedback.Open"), feedback.Content);
        Assert.Equal(Loc.T("Feedback.OpenTip"), ToolTip.GetTip(feedback));
        var overlay = view.FindControl<CheckBox>("OverlaySwitch")!;
        var status = view.FindControl<Grid>("StatusRow")!;
        var menu = view.FindControl<Button>("PanelsMenuButton")!;
        Assert.Equal((1, 1), (Grid.GetColumn(overlay), Grid.GetColumnSpan(overlay)));
        Assert.Equal((0, 2), (Grid.GetRow(menu), Grid.GetColumn(menu)));
        Assert.Equal((1, 0, 3), (Grid.GetRow(status), Grid.GetColumn(status), Grid.GetColumnSpan(status)));

        view.Classes.Add("compact");
        Dispatcher.UIThread.RunJobs();
        Assert.All(["StatusDot", "OverlaySwitch", "PanelsMenuButton", "FeedbackButton"], n => Assert.True(view.FindControl<Control>(n)!.IsVisible, n));
        Assert.False(words.IsVisible);
        // The compact cells: the switch alone across the first row, the lamp in its own cell beside the menu under it.
        // A cell written on the element itself would beat these styles and leave the lamp under the menu's dots.
        Assert.Equal((0, 3), (Grid.GetColumn(overlay), Grid.GetColumnSpan(overlay)));
        Assert.Equal((1, 2), (Grid.GetRow(menu), Grid.GetColumn(menu)));
        Assert.Equal((1, 0, 1), (Grid.GetRow(status), Grid.GetColumn(status), Grid.GetColumnSpan(status)));
    }));

    /// <summary>The turn timer is one number: light while the turn runs, red with the time left on the rope, muted between turns.</summary>
    [Theory]
    [InlineData(true, false, "0:42", "TierPlateText")]
    [InlineData(true, true, "0:09", "Negative")]
    [InlineData(false, false, "0:42", "Muted")]
    public void Turn_timer_is_one_number_red_on_the_rope(bool active, bool rope, string number, string brush) => Headless.Run(() =>
    {
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/"))
        {
            Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml"),
        };
        var app = Application.Current!;
        app.Styles.Add(theme);
        var window = new Window { Width = 400, Height = 200 };
        try
        {
            var panel = new Hearthpulse.UI.Overlay.TurnTimerPanel { DataContext = new Hearthpulse.UI.Overlay.TurnTimerSide("You", active, rope, "0:42", "of 1:15", "", rope ? "0:09" : "") };
            window.Content = panel;
            Dispatcher.UIThread.RunJobs();
            var time = panel.GetLogicalDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("time"));
            Assert.Equal(number, time.Text);
            Assert.True(panel.TryFindResource(brush, out var expected));
            Assert.Same(expected, time.Foreground);
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    /// <summary>The main view over a fresh view model with the theme applied, in English.</summary>
    private static void WithMainView(Action<MainView, MainViewModel> body, AppSettings? settings = null, MainViewModel? model = null, bool deferPages = false)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var theme = new StyleInclude(new Uri("avares://Hearthpulse.UI/"))
        {
            Source = new Uri("avares://Hearthpulse.UI/Themes/Theme.axaml"),
        };
        var app = Application.Current!;
        app.Styles.Add(theme);
        var window = new Window { Width = 1260, Height = 840 };
        model ??= new MainViewModel(TestHistory.At(Path.Combine(AppPaths.Root, $"hp-ux-polish-{Guid.NewGuid():N}.db")), settings ?? new AppSettings(), TestDataFolder.App);
        try
        {
            var view = new MainView();
            if (deferPages)
            {
                view.DeferHiddenPages();
            }

            view.DataContext = model;
            window.Content = view;
            Dispatcher.UIThread.RunJobs();
            body(view, model);
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    }
}
