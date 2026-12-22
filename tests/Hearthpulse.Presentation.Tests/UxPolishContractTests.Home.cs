using System.IO;
using System.Windows;
using System.Windows.Controls;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay3D;
using Hearthpulse.Core.Tracking;
using WpfMain = Hearthpulse.App.Main.MainViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>Home (docs/home-table.md) in the WPF window: a new player's rows, the stage's states and its one main button.</summary>
public sealed partial class UxPolishContractTests
{
    [Fact]
    public async Task Getting_started_says_what_is_ready_and_its_buttons_run_the_existing_actions()
    {
        var model = new WpfMain(History(), new AppSettings(), TestApp.Data);
        await model.RefreshAsync();
        Sta(() =>
        {
            var (window, root) = Open(model, "Home");
            var card = Named<StackPanel>(window, "GettingStartedCard");
            Assert.Equal(Visibility.Visible, card.Visibility);
            Assert.True(card.ActualHeight > 0);
            Assert.Equal(Visibility.Visible, Named<FrameworkElement>(window, "StageWelcome").Visibility);
            Assert.Equal(Visibility.Collapsed, Named<FrameworkElement>(window, "StageGame").Visibility);

            // The logs are not configured, then not found: with no install folder nothing reads as missing, yet they are not ready.
            foreach (var waiting in new[] { LiveSnapshot.Empty with { LogConfigMissing = ["Power"] }, LiveSnapshot.Empty })
            {
                model.Apply(waiting);
                Settle(root);
                Assert.Contains(Loc.T("Main.Home.Ready.NoLogs"), Lines(card));
                Assert.Contains(Loc.T("Main.Home.Ready.TitleSoon"), Lines(card));
                Assert.DoesNotContain(Loc.T("Main.Home.Ready.Logs"), Lines(card));
            }

            model.Apply(LiveSnapshot.Empty with { HearthstoneRunning = true });
            Settle(root);
            Assert.Contains(Loc.T("Main.Home.Ready.Logs"), Lines(card));
            Assert.Contains(Loc.T("Main.Home.Ready.Title"), Lines(card));
            Assert.DoesNotContain(Loc.T("Main.Home.Ready.NoLogs"), Lines(card));

            // The overlay's row follows the switch at the sidebar's foot.
            var overlay = Named<System.Windows.Controls.Primitives.ToggleButton>(window, "OverlaySwitch");
            foreach (var on in new[] { false, true })
            {
                overlay.IsChecked = on;
                Settle(root);
                Assert.Contains(Loc.T(on ? "Main.Home.Ready.Overlay" : "Main.Home.Ready.NoOverlay"), Lines(card));
                Assert.DoesNotContain(Loc.T(on ? "Main.Home.Ready.NoOverlay" : "Main.Home.Ready.Overlay"), Lines(card));
            }

            var imports = 0;
            var arranges = 0;
            window.ReimportRequested += () => imports++;
            window.ArrangeOverlayRequested += () => arranges++;
            Named<Button>(window, "GettingStartedImport").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Named<Button>(window, "GettingStartedArrange").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Assert.Equal((1, 1), (imports, arranges));
            window.Close();
        });

        static List<string> Lines(StackPanel card) => Logical<TextBlock>(card)
            .Where(t => t.Visibility == Visibility.Visible && Ancestors(t).TakeWhile(a => !ReferenceEquals(a, card)).OfType<UIElement>().All(a => a.Visibility == Visibility.Visible)).Select(t => t.Text).ToList();
    }

    [Fact]
    public async Task Stage_shows_the_last_games_table_and_one_main_button()
    {
        var history = History();
        var at = DateTime.Now.AddDays(-1);
        GameRecord Bg(string key, int hours, string? board) => new()
        {
            Key = key, StartedAt = at.AddHours(hours), EndedAt = at.AddHours(hours).AddMinutes(20), Mode = "Battlegrounds", GameType = "GT_BATTLEGROUNDS",
            Result = "Win", Placement = 2, HeroCardId = "TB_BaconShop_HERO_56", FinalBoard = board, Replay = key + ".hpr",
        };
        Assert.True(history.Add(Bg("home-1", 1, """[{"id":"T_ONE","atk":4,"hp":5,"gold":false}]""")));
        var model = new WpfMain(history, new AppSettings(), TestApp.Data);
        await model.RefreshAsync();
        using var server = new ReplayPlayerServer(new ReplayPlayerSources(() => null, () => null, AppPaths.Root, AppPaths.Root));
        Sta(() =>
        {
            var (window, root) = Open(model, "Home");
            Assert.Equal(Visibility.Collapsed, Named<FrameworkElement>(window, "StageWelcome").Visibility);
            Assert.True(Named<BoardStrip>(window, "StageBoard").ActualWidth > 0);
            Assert.Equal(Visibility.Collapsed, Named<TextBlock>(window, "StageNoTable").Visibility);

            // Without the player "Open the game" is the main button; with it the 3D replay is, and the page the second.
            Assert.Equal(["StageOpenMain"], Main());
            model.ReplayPlayer = server;
            Settle(root);
            Assert.Equal(["StageWatch"], Main());
            Assert.Equal(Visibility.Visible, Named<Button>(window, "StageOpen").Visibility);
            model.ReplayPlayer = null;
            window.Close();

            string[] Main() => new[] { "StageOpen", "StageWatch", "StageOpenMain" }.Select(n => Named<Button>(window, n))
                .Where(b => b.Visibility == Visibility.Visible && ReferenceEquals(b.Style, window.FindResource("PrimaryButton"))).Select(b => b.Name).ToArray();
        });

        // The next game kept no board: one line in its place, the row of the game before keeps its board.
        Assert.True(history.Add(Bg("home-2", 3, null)));
        await model.RefreshAsync();
        Sta(() =>
        {
            var (window, _) = Open(model, "Home");
            Assert.Equal((Visibility.Visible, Loc.T("Stats.Bg.NoBoard")), (Named<TextBlock>(window, "StageNoTable").Visibility, Named<TextBlock>(window, "StageNoTable").Text));
            Assert.Equal(Visibility.Collapsed, Named<BoardStrip>(window, "StageBoard").Visibility);
            Assert.Equal("home-1", Assert.Single(Assert.Single(model.HomeDays).Games).Key);
            window.Close();
        });
    }
}
