using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Main;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests;

public sealed partial class LocBindingTests
{
    [Theory]
    [InlineData("ru")]
    [InlineData("en")]
    public async Task Available_update_and_account_actions_fit_after_resizing(string language)
    {
        var dir = TestDataFolder.Scratch("hp-titlebar");
        Directory.CreateDirectory(dir);
        try
        {
            var store = new TokenStore(Path.Combine(dir, "account.dat"));
            using var http = new HttpClient(new UnreachableSite());
            var client = new AccountClient(http, "https://site.test/api/v1/");
            Assert.True(store.Save("ref-1", new AccountUser("u-1", "Anna", Entitlements.None), DateTime.UtcNow.AddDays(20), client.Site));
            var account = new AccountService(client, store, activity: new AccountActivity(null)) { Time = new FakeTimeProvider(DateTimeOffset.UtcNow) };
            await account.RestoreAsync();
            Headless.Run(() => CheckUpdateBar(account, language));
        }
        finally
        {
            TestDataFolder.TryDelete(dir);
        }
    }

    private static void CheckUpdateBar(AccountService account, string language)
    {
        Loc.Instance.SetLanguage(language == "ru" ? Loc.Russian : Loc.English);
        var theme = PageRowsPanelAvaloniaTests.Theme();
        var model = new MainViewModel(HistoryStore.InMemory(), PageRowsPanelAvaloniaTests.NoPool(), TestDataFolder.App);
        var view = new MainView { DataContext = model };
        var window = new Window { Width = 1260, Height = 840, Content = view };
        window.Resources["UiFont"] = FontFamily.Default;
        window.Resources["DisplayFont"] = FontFamily.Default;
        try
        {
            window.Show();
            model.AttachAccount(account);
            model.SetUpdateReady("9.0.0", () => Loc.F("Core.Update.ReadyAtExit", "9.0.0"));
            foreach (var width in new[] { 420, 320, 480, 640, 860, 900, 1040, 1280, 480 })
            {
                window.Width = width;
                PageRowsPanelAvaloniaTests.Settle(window);
                var edge = width < 900 ? 76d : 250d;
                var dismiss = Named<Button>(view, "DismissUpdateButton");
                var close = Assert.IsType<TextBlock>(dismiss.Content);
                Assert.InRange(close.TranslatePoint(default, dismiss)!.Value.X + close.Bounds.Width / 2, dismiss.Bounds.Width / 2 - 1, dismiss.Bounds.Width / 2 + 1);
                var update = Named<Button>(view, "InstallUpdateButton");
                var compact = width - edge < 900;
                Assert.Equal(Loc.T(compact ? "Main.Update.Compact" : "Main.Update.Ready"), update.Content);
                if (compact)
                {
                    Assert.StartsWith((string)update.Content!, Avalonia.Automation.AutomationProperties.GetName(update), StringComparison.Ordinal);
                }

                foreach (var name in new[] { "UpdateWhatsNewButton", "InstallUpdateButton", "DismissUpdateButton", "AccountLinkButton" })
                {
                    var button = Named<Button>(view, name);
                    Assert.True(button.IsEffectivelyVisible && button.Bounds.Width >= 24, $"{width} {name} has width {button.Bounds.Width}");
                    var x = button.TranslatePoint(default, view)!.Value.X;
                    Assert.True(x >= edge - 0.5 && x + button.Bounds.Width <= width + 0.5,
                        $"{width} {name} has x={x} width={button.Bounds.Width}, after {edge}");
                    edge = x + button.Bounds.Width;
                }
            }

            var accountButton = Named<Button>(view, "AccountLinkButton");
            var accountLabel = accountButton.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == model.AccountLinkShort);
            Assert.False(accountLabel.IsEffectivelyVisible);
            var state = accountButton.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("accountIcon"));
            string Glyph(AccountLink expected)
            {
                PageRowsPanelAvaloniaTests.Settle(window);
                Assert.Equal(expected, model.AccountConnection.Link);
                Assert.True(state.IsEffectivelyVisible);
                Assert.Equal(model.AccountLinkTip, Avalonia.Automation.AutomationProperties.GetName(accountButton));
                return Assert.IsType<string>(state.Text);
            }

            var offline = Glyph(AccountLink.Offline);
            account.Activity.Succeeded(SiteService.Account);
            var online = Glyph(AccountLink.Connected);
            model.AccountClock = () => DateTime.UtcNow.AddDays(40);
            account.Activity.Succeeded(SiteService.Account);
            var expired = Glyph(AccountLink.SessionEnded);
            Assert.Equal(3, new[] { offline, online, expired }.Distinct(StringComparer.Ordinal).Count());
            model.DismissUpdateBanner.Execute(null);
            PageRowsPanelAvaloniaTests.Settle(window);
            Assert.True(accountLabel.IsEffectivelyVisible);
            Assert.False(Named<Button>(view, "InstallUpdateButton").IsEffectivelyVisible);

            model.SetUpdateReady("9.0.1", () => Loc.F("Core.Update.ReadyMacPackage", "9.0.1"), opensPackage: true);
            var open = Named<Button>(view, "InstallUpdateButton");
            foreach (var width in new[] { 320, 1280, 480 })
            {
                window.Width = width;
                PageRowsPanelAvaloniaTests.Settle(window);
                Assert.True(open.IsEffectivelyVisible);
                Assert.Equal(Loc.T(width < 1280 ? "Main.Update.OpenCompact" : "Main.Update.OpenPackage"), open.Content);
                Assert.True(accountButton.TranslatePoint(default, view)!.Value.X + accountButton.Bounds.Width <= width + 0.5);
                if (width < 1280)
                {
                    Assert.Equal(Loc.T("Main.Update.OpenPackage"), Avalonia.Automation.AutomationProperties.GetName(open));
                }
            }
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    [Fact]
    public void The_side_switch_keeps_its_whole_track_in_the_collapsed_sidebar() => Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        var view = new MainView { DataContext = new MainViewModel(HistoryStore.InMemory(), PageRowsPanelAvaloniaTests.NoPool(), TestDataFolder.App) };
        var window = new Window { Width = 420, Height = 840, Content = view };
        try
        {
            window.Show();
            PageRowsPanelAvaloniaTests.Settle(window);
            var toggle = Named<CheckBox>(view, "OverlaySwitch");
            var track = toggle.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "Track");
            Assert.Equal(36, track.Bounds.Width);
            var right = track.TranslatePoint(default, toggle)!.Value.X + track.Bounds.Width;
            Assert.True(right <= toggle.Bounds.Width + 0.5, $"Track ends at {right} inside a {toggle.Bounds.Width}-wide switch");
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });
}
