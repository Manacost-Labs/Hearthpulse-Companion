using System.Runtime.CompilerServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>What the desktop app builds late to save memory: the Settings page and the overlay's panels.</summary>
public sealed partial class LocBindingTests
{
    /// <summary>
    /// The Settings page joins the view on its first visit: it shows what was changed elsewhere before that, and filling
    /// its switches, sliders and choices neither saves nor changes a setting.
    /// </summary>
    [Fact]
    public void Settings_opened_late_show_the_current_values_and_save_nothing_by_themselves() => Headless.Run(() =>
    {
        var settings = new AppSettings
        {
            ShowTurnTimer = true, OverlayPanelsUnlocked = true, OverlayScale = 1.3, OverlayOpacity = 0.7,
            PickHints = PickHints.Off, CardPoolHover = CardPoolHover.Ctrl, Language = Loc.English,
        };
        WithMainView((view, model) =>
        {
            var saves = 0;
            view.SettingsChanged += () => saves++;
            var page = view.FindControl<ScrollViewer>("PageSettings")!;
            Assert.Null(page.Parent);

            // The live bar while Settings was never opened: a panel's button and the overlay switch, one save each.
            model.PanelToggles.Single(t => t.Id == nameof(AppSettings.ShowTurnTimer)).IsOn = false;
            var bar = view.FindControl<CheckBox>("OverlaySwitch")!;
            ClickSwitch(bar, on: false);
            Assert.Equal(2, saves);
            Assert.False(settings.ShowTurnTimer);
            Assert.False(settings.OverlayEnabled);
            var before = JsonSerializer.Serialize(settings);

            view.ShowPage("Settings");
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, JsonSerializer.Serialize(settings));
            Assert.Equal(2, saves);
            var timer = page.GetLogicalDescendants().OfType<CheckBox>().Single(c => Equals(c.Content, Loc.T("Widgets.Turn.Setting")));
            Assert.False(timer.IsChecked);
            Assert.False(view.SettingsOverlay.OverlaySetting.IsChecked);
            Assert.True(view.SettingsOverlay.PanelLockSetting.IsChecked);
            Assert.Equal(1.3, view.SettingsOverlay.FindControl<Slider>("SizeSlider")!.Value, 3);

            // From here on the page is live both ways.
            timer.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(settings.ShowTurnTimer);
            Assert.Equal(3, saves);
            view.SettingsOverlay.OverlaySetting.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.True(settings.OverlayEnabled);
            Assert.True(bar.IsChecked);
            ClickSwitch(bar, on: false);
            Assert.False(view.SettingsOverlay.OverlaySetting.IsChecked);
        }, settings, deferPages: true);
    });

    /// <summary>
    /// The host applies the settings while SettingsChanged runs (the session, the overlay, autostart), so the switch or
    /// slider moved must have reached them by then. Avalonia writes a two-way binding back only after the control's event.
    /// </summary>
    [Fact]
    public void A_settings_switch_or_slider_is_written_before_the_host_applies_it() => Headless.Run(() =>
    {
        var settings = new AppSettings { ShowTurnTimer = false, OverlayEnabled = false, OverlayScale = 1 };
        WithMainView((view, _) =>
        {
            var applied = new List<(bool Timer, bool Overlay, double Scale)>();
            view.SettingsChanged += () => applied.Add((settings.ShowTurnTimer, settings.OverlayEnabled, settings.OverlayScale));
            view.FindControl<ScrollViewer>("PageSettings")!.GetLogicalDescendants().OfType<CheckBox>()
                .Single(c => Equals(c.Content, Loc.T("Widgets.Turn.Setting"))).IsChecked = true;
            view.SettingsOverlay.OverlaySetting.IsChecked = true;
            Assert.True(view.FindControl<CheckBox>("OverlaySwitch")!.IsChecked);
            view.SettingsOverlay.FindControl<Slider>("SizeSlider")!.Value = 1.2;
            Assert.Equal([(true, false, 1), (true, true, 1), (true, true, 1.2)], applied);
        }, settings);
    });

    /// <summary>The search over the settings works on the first visit too: its index reads the page's texts.</summary>
    [Fact]
    public void Settings_search_finds_an_option_on_the_first_visit() => Headless.Run(() => WithMainView((view, model) =>
    {
        view.ShowPage("Settings");
        Dispatcher.UIThread.RunJobs();
        model.SettingsQuery = Loc.T("Widgets.Turn.Setting");
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(model.SettingsIndex!(), e => e.Label == Loc.T("Widgets.Turn.Setting"));
    }, deferPages: true));

    /// <summary>
    /// The overlay's panels are let go a minute after the game (Desktop <c>OverlayWindow</c>) while their view model lives
    /// on: once the data context is cleared nothing keeps them.
    /// </summary>
    [Fact]
    public void Overlay_panels_let_go_are_collected_while_their_view_model_lives_on() => Headless.Run(() =>
    {
        var app = Application.Current!;
        var theme = Theme();
        var window = new Window { Width = 1920, Height = 1080 };
        window.Resources["UiFont"] = Avalonia.Media.FontFamily.Default;
        try
        {
            var model = new OverlayViewModel();
            window.Show();
            var view = ShowAndLetGo(window, model);
            for (var i = 0; i < 5 && view.IsAlive; i++)
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            Assert.False(view.IsAlive);

            // Built again for the next game, over the same view model.
            var next = new OverlayView { DataContext = model };
            window.Content = next;
            next.Fit(1920, 1080);
            Dispatcher.UIThread.RunJobs();
            Assert.NotEmpty(next.GetLogicalDescendants().OfType<MovablePanel>());
        }
        finally
        {
            window.Close();
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ShowAndLetGo(Window window, OverlayViewModel model)
    {
        var view = new OverlayView { DataContext = model };
        window.Content = view;
        view.Fit(1920, 1080);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        window.Content = null;
        view.DataContext = null;
        Dispatcher.UIThread.RunJobs();
        return new WeakReference(view);
    }

    private static void ClickSwitch(CheckBox box, bool on)
    {
        box.IsChecked = on;
        box.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }
}
