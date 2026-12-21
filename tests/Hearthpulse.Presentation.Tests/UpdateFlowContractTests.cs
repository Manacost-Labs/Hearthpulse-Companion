using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Updates;
using WpfMain = Hearthpulse.App.Main.MainViewModel;
using AvaMain = Hearthpulse.UI.Main.MainViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// Settings → About and the top banner over the shared update flow, in both apps' view models: the download progress,
/// "Retry" after a failed round, the last check and the channel, the dismissable "Update ready — restart" banner,
/// "Install on exit" and "What's new" before the restart.
/// </summary>
public sealed class UpdateFlowContractTests
{
    private static readonly Uri Page = new("https://github.com/Zulut30/Hearthpulse_App/releases/tag/v0.16.0");

    private static Func<string> AtExit(string version) => () => Loc.F("Core.Update.ReadyAtExit", version);

    private static dynamic Model(bool wpf)
    {
        var history = TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));
        return wpf ? new WpfMain(history, new AppSettings(), TestApp.Data) : new AvaMain(history, new AppSettings(), TestApp.Data);
    }

    private static string Mb(long bytes) => (bytes / 1048576.0).ToString("0.0", CultureInfo.CurrentCulture);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_download_shows_its_progress_and_ends_in_the_restart_actions(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var model = Model(wpf);
        Assert.False((bool)model.UpdateDownloading);
        Assert.Equal(string.Empty, (string)model.UpdateProgressText);

        model.SetUpdateProgress(new UpdateProgress("0.16.0", 5 * 1048576L, 20 * 1048576L));

        Assert.True((bool)model.UpdateDownloading);
        Assert.Equal(0.25, (double)model.UpdateProgressValue);
        Assert.False((bool)model.UpdateProgressIndeterminate);
        Assert.Equal(Loc.F("Settings.About.Downloading", "0.16.0", Mb(5 * 1048576L), Mb(20 * 1048576L)), (string)model.UpdateProgressText);
        Assert.StartsWith("Скачиваю 0.16.0", (string)model.UpdateProgressText, StringComparison.Ordinal);

        model.SetUpdateProgress(new UpdateProgress("0.16.0", 1048576L, null));
        Assert.True((bool)model.UpdateProgressIndeterminate);
        Assert.Equal(Loc.F("Settings.About.DownloadingUnknown", "0.16.0", Mb(1048576L)), (string)model.UpdateProgressText);

        model.SetUpdateReady("0.16.0", AtExit("0.16.0"));
        Assert.False((bool)model.UpdateDownloading);
        Assert.True((bool)model.UpdateActionsShown);
        Assert.True((bool)model.UpdateBannerShown);
        Assert.Equal(UpdatePhase.Ready, (UpdatePhase)model.UpdatePhase);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_failed_round_shows_the_error_and_retry_asks_again(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf);
        var asked = 0;
        model.UpdateCheckRequested += new Action(() => asked++);
        Assert.False((bool)model.UpdateRetryShown);

        model.CheckUpdatesNow.Execute(null);
        model.UpdateCheckFailed(new Func<string>(() => "Could not check for updates: no network."));

        Assert.True((bool)model.UpdateRetryShown);
        Assert.Equal("Could not check for updates: no network.", (string)model.UpdateStatus);
        Assert.False((bool)model.UpdateChecking);

        model.RetryUpdate.Execute(null);

        Assert.Equal(2, asked);
        Assert.True((bool)model.UpdateChecking);
        Assert.False((bool)model.UpdateRetryShown);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_download_that_failed_on_the_way_offers_retry_and_the_download_page(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf);

        model.SetUpdateProgress(new UpdateProgress("0.16.0", 1, 10));
        model.SetUpdateRetry("0.16.0", Page, new Func<string>(() => Loc.F("Host.Update.DownloadFailed", "0.16.0")));

        Assert.False((bool)model.UpdateDownloading);
        Assert.True((bool)model.UpdateRetryShown);
        Assert.True((bool)model.DownloadUpdateShown);
        Assert.Equal(Loc.F("Host.Update.DownloadFailed", "0.16.0"), (string)model.UpdateStatus);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_version_left_to_the_player_gets_a_clear_download_and_no_retry(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var model = Model(wpf);

        model.SetUpdateManual("0.16.0", Page, new Func<string>(() => Loc.F("Core.Update.PublisherRefused", "0.16.0")));

        Assert.True((bool)model.DownloadUpdateShown);
        Assert.Equal("Скачать 0.16.0", (string)model.DownloadUpdateText);
        Assert.False((bool)model.UpdateRetryShown);
        Assert.Equal(UpdatePhase.Available, (UpdatePhase)model.UpdatePhase);
        Assert.Equal(Loc.F("Core.Update.PublisherRefused", "0.16.0"), (string)model.UpdateStatus);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_last_check_and_the_channel_follow_the_language(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf);
        Assert.Equal(Loc.T("Settings.About.LastCheckNever"), (string)model.LastCheckText);
        Assert.Equal("Channel: stable", (string)model.UpdateChannelText);

        var saved = new DateTimeOffset(2026, 12, 16, 8, 0, 0, TimeSpan.Zero);
        model.SetLastChecked(saved);
        Assert.Equal(Loc.F("Settings.About.LastCheck", saved.ToLocalTime().ToString("g", Loc.DateCulture)), (string)model.LastCheckText);

        var at = new DateTimeOffset(2026, 12, 17, 9, 30, 0, TimeSpan.Zero);
        model.UpdateCheckFinished(new UpdateCheck(UpdateCheckOutcome.UpToDate, null, "Hearthpulse is up to date.") { CheckedAt = at });
        Assert.Equal(Loc.F("Settings.About.LastCheck", at.ToLocalTime().ToString("g", Loc.DateCulture)), (string)model.LastCheckText);
        Assert.Equal("Hearthpulse is up to date.", (string)model.UpdateStatus);
        Assert.Equal(UpdatePhase.UpToDate, (UpdatePhase)model.UpdatePhase);

        Loc.Instance.SetLanguage(Loc.Russian);
        Assert.Equal("Канал: стабильный", (string)model.UpdateChannelText);
        Assert.Equal(Loc.F("Settings.About.LastCheck", at.ToLocalTime().ToString("g", Loc.DateCulture)), (string)model.LastCheckText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_banner_can_be_dismissed_until_a_newer_version_and_the_update_stays_in_about(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf);
        model.SetUpdateReady("0.16.0", AtExit("0.16.0"));
        Assert.True((bool)model.UpdateBannerShown);

        model.DismissUpdateBanner.Execute(null);

        Assert.False((bool)model.UpdateBannerShown);
        Assert.True((bool)model.UpdateReady);
        Assert.True((bool)model.UpdateActionsShown);
        Assert.Equal(Loc.F("Core.Update.ReadyAtExit", "0.16.0"), (string)model.UpdateStatus);

        model.SetUpdateReady("0.16.1", AtExit("0.16.1"));
        Assert.True((bool)model.UpdateBannerShown);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Install_on_exit_is_remembered_tells_the_host_and_hides_the_banner(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var model = Model(wpf);
        var requested = 0;
        model.InstallAtExitRequested += new Action(() => requested++);

        model.InstallUpdateAtExit.Execute(null);
        Assert.Equal(0, requested);

        model.SetUpdateReady("0.16.0", AtExit("0.16.0"));
        model.InstallUpdateAtExit.Execute(null);

        Assert.Equal(1, requested);
        Assert.True((bool)model.UpdateInstallsAtExit);
        Assert.False((bool)model.UpdateBannerShown);
        Assert.Equal(Loc.F("Settings.About.InstallAtExitChosen", "0.16.0"), (string)model.InstallAtExitText);

        model.InstallUpdateAtExit.Execute(null);
        Assert.Equal(1, requested);
        Assert.Equal("0.16.0", (string)model.InstallAtExitVersion);
        model.SetUpdateReady("0.17.0", AtExit("0.17.0"));
        Assert.False((bool)model.UpdateInstallsAtExit);
        Assert.Null((string?)model.InstallAtExitVersion);
        model.InstallUpdateAtExit.Execute(null);
        Assert.Equal("0.17.0", (string)model.InstallAtExitVersion);
        Assert.Equal(2, requested);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Whats_new_in_the_banner_unfolds_the_notes_and_opens_about(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var model = Model(wpf);
        var opened = 0;
        model.WhatsNewRequested += new Action(() => opened++);
        model.SetReleaseNotes("0.16.0", "Faster start.", Page);
        model.SetUpdateReady("0.16.0", AtExit("0.16.0"));

        model.ShowWhatsNew.Execute(null);

        Assert.Equal(1, opened);
        Assert.True((bool)model.ReleaseNotesShown);
        Assert.Equal("Что нового", Loc.T("Main.Update.WhatsNew"));
    }

    [Fact]
    public void The_new_texts_exist_in_both_languages()
    {
        string[] keys =
        [
            "Settings.About.CheckNow", "Settings.About.LastCheck", "Settings.About.LastCheckNever", "Settings.About.Channel",
            "Settings.About.ChannelStable", "Settings.About.Downloading", "Settings.About.DownloadingUnknown", "Settings.About.Retry",
            "Settings.About.RetryTip", "Settings.About.RestartNow", "Settings.About.InstallAtExit", "Settings.About.InstallAtExitTip",
            "Settings.About.InstallAtExitChosen", "Settings.About.DownloadManualTip", "Main.Update.WhatsNew", "Main.Update.WhatsNewTip",
            "Main.Update.Dismiss", "Core.Update.RolledBack", "Core.Update.PublisherRefused",
        ];
        foreach (var language in new[] { Loc.English, Loc.Russian })
        {
            Loc.Instance.SetLanguage(language);
            Assert.All(keys, key => Assert.NotEqual(key, Loc.T(key)));
        }

        Loc.Instance.SetLanguage(Loc.Russian);
        Assert.Equal("Проверить обновления", Loc.T("Settings.About.CheckNow"));
        Assert.Equal("Установить при выходе", Loc.T("Settings.About.InstallAtExit"));
        Loc.Instance.SetLanguage(Loc.English);
        Assert.Equal("Check for updates", Loc.T("Settings.About.CheckNow"));
    }
}
