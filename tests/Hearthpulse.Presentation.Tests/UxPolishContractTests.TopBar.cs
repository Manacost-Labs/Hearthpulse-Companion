using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Localization;
using WpfMain = Hearthpulse.App.Main.MainViewModel;

namespace Hearthpulse.Presentation.Tests;

public sealed partial class UxPolishContractTests
{
    [Theory]
    [InlineData("ru")]
    [InlineData("en")]
    public async Task The_update_and_window_controls_stay_on_screen_at_full_interface_scale(string language)
    {
        using var http = new HttpClient(new TopBarSite());
        var client = new AccountClient(http, "https://site.test/api/v1/");
        var store = new TokenStore(Path.Combine(AppPaths.Root, $"account-title-{Guid.NewGuid():N}.dat"));
        Assert.True(store.Save("ref-start", new AccountUser("u-1", "Anna", Entitlements.None), DateTime.UtcNow.AddDays(20), client.Site));
        var account = new AccountService(client, store);
        await account.RestoreAsync();
        Sta(() =>
        {
            Loc.Instance.SetLanguage(language == "ru" ? Loc.Russian : Loc.English);
            var model = new WpfMain(History(), new AppSettings { InterfaceScale = AppSettings.MaxInterfaceScale }, TestApp.Data);
            model.AttachAccount(account);
            model.SetUpdateReady("9.0.0", () => Loc.F("Core.Update.ReadyAtExit", "9.0.0"));
            var (window, root) = Open(model, "Settings", "Overlay", 1040);
            try
            {
                Assert.True(model.AccountLinkOk);
                var caption = Named<StackPanel>(window, "CaptionButtons");
                var update = Named<Button>(window, "InstallUpdateButton");
                foreach (var width in new[] { 1040, 1440, 1040 })
                {
                    root.Measure(new Size(width, 840));
                    root.Arrange(new Rect(0, 0, width, 840));
                    Settle(root);
                    var edge = 250 * model.InterfaceScale;
                    foreach (var name in new[] { "UpdateWhatsNewButton", "InstallUpdateButton", "DismissUpdateButton", "AccountLinkButton" })
                    {
                        var button = Named<Button>(window, name);
                        Assert.Equal(Visibility.Visible, button.Visibility);
                        var left = button.TranslatePoint(default, root).X;
                        Assert.True(left >= edge - 1, $"{name} at {left}, previous ends at {edge}");
                        edge = button.TranslatePoint(new Point(button.ActualWidth, 0), root).X;
                    }

                    var start = caption.TranslatePoint(default, root).X;
                    Assert.Equal(Loc.T(width < 1440 ? "Main.Update.Compact" : "Main.Update.Ready"), update.Content);
                    Assert.StartsWith((string)update.Content, System.Windows.Automation.AutomationProperties.GetName(update), StringComparison.Ordinal);
                    var end = caption.TranslatePoint(new Point(caption.ActualWidth, 0), root).X;
                    Assert.True(start >= edge - 1 && end <= width + 1, $"Caption spans {start}..{end} after {edge}, available width {width}");
                }
            }
            finally
            {
                window.Close();
                Loc.Instance.SetLanguage(Loc.English);
            }
        });
    }

    private sealed class TopBarSite : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var json = request.RequestUri!.AbsolutePath.EndsWith("/oauth/token", StringComparison.Ordinal)
                ? """{"access_token":"acc","refresh_token":"ref-current","expires_in":900,"token_type":"Bearer"}"""
                : """{"user":{"id":"u-1","name":"Anna"},"subscription":{"hasAccess":false}}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json) });
        }
    }
}
