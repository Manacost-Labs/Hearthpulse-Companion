using Hearthpulse.Core.Updates;

namespace Hearthpulse.Tests;

/// <summary>
/// The update state machine both UIs share: a downloaded update is not undone by later results, a failed round offers
/// "Retry", the banner once dismissed stays hidden for that version only, "Install on exit" is per version, and a
/// failed install stays visible until a newer version is downloaded.
/// </summary>
public sealed class UpdateFlowTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 17, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_new_flow_has_not_checked_and_offers_nothing()
    {
        var flow = new UpdateFlow();
        Assert.Equal(UpdatePhase.NotChecked, flow.Phase);
        Assert.False(flow.Checking);
        Assert.False(flow.BannerShown);
        Assert.False(flow.CanRetry);
        Assert.False(flow.InstallsAtExit);
        Assert.Null(flow.LastChecked);
    }

    [Theory]
    [InlineData(UpdateCheckOutcome.UpToDate, UpdatePhase.UpToDate)]
    [InlineData(UpdateCheckOutcome.Available, UpdatePhase.Available)]
    [InlineData(UpdateCheckOutcome.Failed, UpdatePhase.Failed)]
    public void A_finished_check_sets_the_phase_and_the_time(UpdateCheckOutcome outcome, UpdatePhase expected)
    {
        var flow = new UpdateFlow();
        Assert.True(flow.BeginCheck());
        Assert.True(flow.Checking);

        Assert.True(flow.Checked(outcome, At));

        Assert.False(flow.Checking);
        Assert.Equal(expected, flow.Phase);
        Assert.Equal(At, flow.LastChecked);
        Assert.False(flow.Checked(outcome, At));
    }

    [Fact]
    public void A_failed_round_offers_retry_until_the_next_check_starts()
    {
        var flow = new UpdateFlow();
        flow.BeginCheck();
        flow.Failed();
        Assert.Equal(UpdatePhase.Failed, flow.Phase);
        Assert.True(flow.CanRetry);

        flow.BeginCheck();
        Assert.False(flow.CanRetry);
        flow.Checked(UpdateCheckOutcome.UpToDate, At);
        Assert.False(flow.CanRetry);
        Assert.Equal(UpdatePhase.UpToDate, flow.Phase);
    }

    [Fact]
    public void A_refused_check_only_ends_checking()
    {
        var flow = new UpdateFlow();
        flow.Checked(UpdateCheckOutcome.UpToDate, At);
        flow.BeginCheck();

        Assert.True(flow.Refused());

        Assert.False(flow.Checking);
        Assert.Equal(UpdatePhase.UpToDate, flow.Phase);
        Assert.Equal(At, flow.LastChecked);
    }

    [Fact]
    public void A_download_goes_from_progress_to_ready_with_the_banner()
    {
        var flow = new UpdateFlow();
        flow.Checked(UpdateCheckOutcome.Available, At);

        Assert.True(flow.Downloading(new UpdateProgress("0.16.0", 10, 100)));
        Assert.Equal(UpdatePhase.Downloading, flow.Phase);
        Assert.Equal(0.1, flow.Progress!.Fraction);
        Assert.False(flow.BannerShown);

        // A check finishing meanwhile does not end the download's phase.
        flow.Checked(UpdateCheckOutcome.Available, At.AddMinutes(1));
        Assert.Equal(UpdatePhase.Downloading, flow.Phase);

        Assert.True(flow.Staged("0.16.0"));
        Assert.Equal(UpdatePhase.Ready, flow.Phase);
        Assert.Null(flow.Progress);
        Assert.Equal("0.16.0", flow.ReadyVersion);
        Assert.True(flow.BannerShown);
    }

    [Fact]
    public void A_waiting_update_is_not_undone_by_later_failures_or_answers()
    {
        var flow = new UpdateFlow();
        flow.Staged("0.16.0");

        flow.Failed();
        Assert.Equal(UpdatePhase.Ready, flow.Phase);
        flow.Checked(UpdateCheckOutcome.Failed, At);
        Assert.Equal(UpdatePhase.Ready, flow.Phase);
        flow.Checked(UpdateCheckOutcome.UpToDate, At);
        Assert.Equal(UpdatePhase.Ready, flow.Phase);
        flow.Manual();
        Assert.Equal(UpdatePhase.Ready, flow.Phase);
        Assert.False(flow.CanRetry);
        Assert.True(flow.BannerShown);
    }

    [Fact]
    public void Progress_of_a_version_not_newer_than_the_waiting_one_is_ignored_and_a_failed_newer_download_keeps_it()
    {
        var flow = new UpdateFlow();
        flow.Staged("0.16.0");

        Assert.False(flow.Downloading(new UpdateProgress("0.16.0", 1, 2)));
        Assert.False(flow.Downloading(new UpdateProgress("0.15.0", 1, 2)));
        Assert.Equal(UpdatePhase.Ready, flow.Phase);

        Assert.True(flow.Downloading(new UpdateProgress("0.17.0", 1, null)));
        Assert.Equal(UpdatePhase.Downloading, flow.Phase);
        Assert.Null(flow.Progress!.Fraction);

        Assert.True(flow.DownloadFailed());
        Assert.Equal(UpdatePhase.Ready, flow.Phase);
        Assert.Null(flow.Progress);
        Assert.Equal("0.16.0", flow.ReadyVersion);
    }

    [Fact]
    public void A_failed_download_without_a_waiting_update_is_a_failure_to_retry()
    {
        var flow = new UpdateFlow();
        flow.Downloading(new UpdateProgress("0.16.0", 5, 10));
        flow.DownloadFailed();
        Assert.Equal(UpdatePhase.Failed, flow.Phase);
        Assert.True(flow.CanRetry);
        Assert.Null(flow.Progress);
    }

    [Fact]
    public void A_version_left_to_the_player_is_available()
    {
        var flow = new UpdateFlow();
        flow.BeginCheck();
        Assert.True(flow.Manual());
        Assert.Equal(UpdatePhase.Available, flow.Phase);
        Assert.False(flow.Checking);
    }

    [Fact]
    public void A_dismissed_banner_stays_hidden_for_that_version_and_comes_back_for_a_newer_one()
    {
        var flow = new UpdateFlow();
        flow.Staged("0.16.0");

        Assert.True(flow.DismissBanner());
        Assert.False(flow.BannerShown);
        Assert.Equal(UpdatePhase.Ready, flow.Phase);
        Assert.False(flow.DismissBanner());

        flow.Staged("0.16.0");
        Assert.False(flow.BannerShown);

        flow.Staged("0.17.0");
        Assert.True(flow.BannerShown);
    }

    [Fact]
    public void Install_on_exit_is_remembered_for_the_waiting_version_and_hides_the_banner()
    {
        var flow = new UpdateFlow();
        Assert.False(flow.ChooseInstallAtExit());
        Assert.False(flow.InstallsAtExit);

        flow.Staged("0.16.0");
        Assert.True(flow.ChooseInstallAtExit());
        Assert.True(flow.InstallsAtExit);
        Assert.Equal("0.16.0", flow.InstallAtExitVersion);
        Assert.False(flow.BannerShown);

        flow.Staged("0.17.0");
        Assert.False(flow.InstallsAtExit);
        Assert.True(flow.BannerShown);
    }

    [Fact]
    public void A_failed_install_shows_until_a_newer_version_is_downloaded()
    {
        var flow = new UpdateFlow();
        Assert.True(flow.InstallFailed("0.16.0"));
        Assert.True(flow.ShowsInstallFailure);

        flow.Staged("0.16.0");
        Assert.True(flow.ShowsInstallFailure);
        Assert.Equal("0.16.0", flow.InstallFailedVersion);

        flow.Staged("0.16.1");
        Assert.False(flow.ShowsInstallFailure);
        Assert.Null(flow.InstallFailedVersion);
    }

    [Fact]
    public void The_saved_last_check_is_read_once_and_never_overrides_a_newer_one()
    {
        var flow = new UpdateFlow();
        Assert.False(flow.Restore(null));
        Assert.True(flow.Restore(At));
        Assert.Equal(At, flow.LastChecked);
        Assert.False(flow.Restore(At.AddDays(-1)));

        flow.Checked(UpdateCheckOutcome.UpToDate, At.AddHours(1));
        Assert.Equal(At.AddHours(1), flow.LastChecked);
        flow.Checked(UpdateCheckOutcome.UpToDate, null);
        Assert.Equal(At.AddHours(1), flow.LastChecked);
    }
}
