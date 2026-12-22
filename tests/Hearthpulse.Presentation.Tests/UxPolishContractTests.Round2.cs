using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using AvaMain = Hearthpulse.UI.Main.MainViewModel;
using WpfMain = Hearthpulse.App.Main.MainViewModel;
using WpfOverlay = Hearthpulse.App.Overlay.OverlayViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The second usability pass (TASK-2026-10-29-ux-round2) in the WPF window laid out off screen with the real theme and
/// fonts, and in both hosts' view models.
/// </summary>
public sealed partial class UxPolishContractTests
{
    [Fact]
    public void Setup_banner_wraps_a_long_warning_inside_its_card() => Sta(() =>
    {
        var model = new WpfMain(History(), new AppSettings(), TestApp.Data);
        // The narrowest window and every log missing: the warning is far longer than one line.
        var (window, root) = Open(model, "Home", width: 1040);
        model.Apply(LiveSnapshot.Empty with
        {
            LogConfigMissing = ["Power", "LoadingScreen", "Decks", "Arena", "Achievements", "FullScreenFX", "Zone", "Asset", "Net", "Bob", "Gameplay", "Store"],
        });
        Settle(root);

        var banner = Named<Border>(window, "SetupBanner");
        var text = Named<TextBlock>(window, "SetupWarningText");
        Assert.Equal(Visibility.Visible, banner.Visibility);
        Assert.Equal(model.SetupWarning, text.Text);
        Assert.Equal(TextWrapping.Wrap, text.TextWrapping);
        // Inside the card's padding, right of the glyph: measured against its column, not at full length.
        var inner = banner.ActualWidth - banner.Padding.Left - banner.Padding.Right - banner.BorderThickness.Left - banner.BorderThickness.Right;
        Assert.True(text.ActualWidth <= inner + 0.5, $"text {text.ActualWidth} in {inner}");
        Assert.True(text.TranslatePoint(new Point(text.ActualWidth, 0), banner).X <= banner.ActualWidth - banner.Padding.Right + 0.5);
        Assert.True(text.ActualHeight >= 1.8 * text.FontSize, $"one line only: {text.ActualHeight}");
        window.Close();
    });

    [Fact]
    public void Overlay_size_and_opacity_sit_right_under_the_master_switch() => Sta(() =>
    {
        var model = new WpfMain(History(), new AppSettings(), TestApp.Data);
        var (window, _) = Open(model, "Settings", "Overlay");
        var master = Named<CheckBox>(window, "OverlaySetting");
        var switches = Named<StackPanel>(window, "OverlayPanelSwitches");
        var card = Assert.IsType<StackPanel>(master.Parent);
        var blocks = card.Children.Cast<UIElement>().ToList();
        // They act on the whole overlay, so they sit in the master switch's card, before the panels' cards.
        var tab = Assert.IsType<StackPanel>(switches.Parent);
        Assert.True(tab.Children.IndexOf((UIElement)card.Parent) < tab.Children.IndexOf(switches));

        foreach (var path in new[] { "OverlayScale", "OverlayOpacity" })
        {
            var slider = Logical<Slider>(card).Single(s => System.Windows.Data.BindingOperations.GetBinding(s, System.Windows.Controls.Primitives.RangeBase.ValueProperty)?.Path?.Path == path);
            Assert.DoesNotContain(slider, Logical<Slider>(switches));
            var block = blocks.Single(b => b == slider || Logical<Slider>(b).Contains(slider));
            Assert.True(blocks.IndexOf(master) < blocks.IndexOf(block), path);
        }

        window.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Arena_and_battlegrounds_pages_say_unavailable_when_loading_failed(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        try
        {
            dynamic model = wpf ? new WpfMain(History(), new AppSettings(), TestApp.Data) : new AvaMain(History(), new AppSettings(), TestApp.Data);

            // Arena: loading until the host answers, then "unavailable" when its load failed.
            Assert.True((bool)model.ArenaCommunityLoading);
            Assert.False((bool)model.ArenaCommunityUnavailable);
            model.ArenaMetaUnavailable();
            Assert.False((bool)model.ArenaCommunityLoading);
            Assert.True((bool)model.ArenaCommunityUnavailable);
            // Numbers without classes are unavailable too; numbers with classes clear it at once, before the rows are built.
            model.SetArenaMeta(new ArenaMeta([], []));
            Assert.True((bool)model.ArenaCommunityUnavailable);
            model.SetArenaMeta(new ArenaMeta([], [new ArenaClassStat("MAGE", 0.52, 0.1, 0.05, 1000)]));
            Assert.False((bool)model.ArenaCommunityUnavailable);
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    [Fact]
    public void Arena_community_shows_loading_then_unavailable() => Sta(() =>
    {
        // The theme and the main look, as the main window merges them (StatsXamlLoadTests).
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Clear();
        app.Resources.MergedDictionaries.Add(ThemeEngine.Build(ThemePalette.Resolve(ThemePalette.DefaultName, 0, 0, 1)));
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Hearthpulse;component/Main/MainLook.xaml") });
        var model = new WpfMain(History(), new AppSettings(), TestApp.Data);
        var view = new Hearthpulse.App.Main.Stats.ArenaStatsView { DataContext = model };
        var host = new Border { Child = view };
        host.Measure(new Size(1180, 4000));
        host.Arrange(new Rect(0, 0, 1180, 4000));
        Settle(host);
        var empty = view.FindResource("EmptyState");
        AssertOne("Arena.Page.CommunityLoading");

        model.ArenaMetaUnavailable();
        Settle(host);
        AssertOne("Arena.Page.CommunityEmpty");

        void AssertOne(string key)
        {
            // The community card: the one under the "Class numbers" heading.
            var card = (Panel)Logical<Hearthpulse.App.Controls.Ornament>(view).Single(o => o.Text == Loc.T("Arena.Page.Community")).Parent;
            var shown = card.Children.OfType<ContentControl>().Where(c => ReferenceEquals(c.Style, empty) && c.Visibility == Visibility.Visible).ToList();
            Assert.Equal(Loc.T(key), Assert.Single(shown).Content);
        }
    });
}
