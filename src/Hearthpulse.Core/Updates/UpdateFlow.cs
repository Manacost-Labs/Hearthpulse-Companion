namespace Hearthpulse.Core.Updates;

/// <summary>Where the update of this copy stands, as Settings → About and the top banner show it.</summary>
public enum UpdatePhase
{
    /// <summary>No check has finished in this run.</summary>
    NotChecked,

    /// <summary>The last check found nothing newer.</summary>
    UpToDate,

    /// <summary>A newer version is out that this copy does not download by itself (portable, switched off, refused).</summary>
    Available,

    /// <summary>A newer version is being downloaded (<see cref="UpdateFlow.Progress"/>).</summary>
    Downloading,

    /// <summary>A newer version is downloaded and verified: it installs at exit or on "Restart now".</summary>
    Ready,

    /// <summary>The last check or download failed; "Retry" asks again.</summary>
    Failed,
}

/// <summary>
/// The update state machine both UIs share (pure: no clock, no network, no UI). The rules:
/// <list type="bullet">
/// <item>a downloaded update (Ready) is not undone by a later failed check, an "up to date" answer or a failed download
/// of a newer version: it still installs;</item>
/// <item>a failed install from the previous run stays visible until a newer version is downloaded;</item>
/// <item>progress counts only while downloading, and only for that version;</item>
/// <item>the banner, once dismissed, stays hidden for that version and comes back for a newer one;</item>
/// <item>"Install on exit" is remembered per version.</item>
/// </list>
/// Every method returns true when something visible changed.
/// </summary>
public sealed class UpdateFlow
{
    public UpdatePhase Phase { get; private set; } = UpdatePhase.NotChecked;

    /// <summary>A check is running.</summary>
    public bool Checking { get; private set; }

    /// <summary>When the last check finished (this run or, at start, the saved one).</summary>
    public DateTimeOffset? LastChecked { get; private set; }

    /// <summary>The download in progress; null outside <see cref="UpdatePhase.Downloading"/>.</summary>
    public UpdateProgress? Progress { get; private set; }

    /// <summary>The downloaded version; null while none is.</summary>
    public string? ReadyVersion { get; private set; }

    /// <summary>The version the previous run failed to install; null when none did.</summary>
    public string? InstallFailedVersion { get; private set; }

    /// <summary>The version whose banner the player dismissed.</summary>
    public string? DismissedVersion { get; private set; }

    /// <summary>The version the player chose to install at exit (no restart now).</summary>
    public string? InstallAtExitVersion { get; private set; }

    /// <summary>"Update ready — restart" shows in the top bar.</summary>
    public bool BannerShown => Phase == UpdatePhase.Ready && ReadyVersion is not null && DismissedVersion != ReadyVersion;

    /// <summary>The failed install from the previous run is what the status line says.</summary>
    public bool ShowsInstallFailure => InstallFailedVersion is not null && (ReadyVersion is null || ReadyVersion == InstallFailedVersion);

    /// <summary>"Retry" is offered: the last round failed and no update is waiting.</summary>
    public bool CanRetry => Phase == UpdatePhase.Failed && !Checking;

    /// <summary>The player chose "Install on exit" for the waiting version.</summary>
    public bool InstallsAtExit => ReadyVersion is not null && InstallAtExitVersion == ReadyVersion;

    /// <summary>The saved moment of the last check, read at start.</summary>
    public bool Restore(DateTimeOffset? lastChecked)
    {
        if (lastChecked is null || LastChecked is not null)
        {
            return false;
        }

        LastChecked = lastChecked;
        return true;
    }

    /// <summary>A check started.</summary>
    public bool BeginCheck() => Change(() => Checking = true);

    /// <summary>The check was refused before it was sent (a check moments ago, GitHub's limit): nothing else changes.</summary>
    public bool Refused() => Change(() => Checking = false);

    /// <summary>A check finished with <paramref name="outcome"/> at <paramref name="at"/>.</summary>
    public bool Checked(UpdateCheckOutcome outcome, DateTimeOffset? at) => Change(() =>
    {
        Checking = false;
        LastChecked = at ?? LastChecked;
        if (Phase is UpdatePhase.Ready or UpdatePhase.Downloading)
        {
            // A waiting update stays; a download in progress reports its own end.
            return;
        }

        Phase = outcome switch
        {
            UpdateCheckOutcome.UpToDate => UpdatePhase.UpToDate,
            UpdateCheckOutcome.Available => UpdatePhase.Available,
            _ => UpdatePhase.Failed,
        };
    });

    /// <summary>A download reports its progress. Ignored for a version not newer than the one already waiting.</summary>
    public bool Downloading(UpdateProgress progress) => Change(() =>
    {
        if (ReadyVersion is not null && UpdateService.CompareVersions(progress.Version, ReadyVersion) <= 0)
        {
            return;
        }

        Phase = UpdatePhase.Downloading;
        Progress = progress;
    });

    /// <summary>A version is downloaded and verified.</summary>
    public bool Staged(string version) => Change(() =>
    {
        Checking = false;
        Phase = UpdatePhase.Ready;
        Progress = null;
        ReadyVersion = version;
        if (InstallFailedVersion is not null && UpdateService.CompareVersions(version, InstallFailedVersion) > 0)
        {
            InstallFailedVersion = null;
        }
    });

    /// <summary>The download or signature fetch of a newer version failed (worth a retry).</summary>
    public bool DownloadFailed() => Change(() =>
    {
        Checking = false;
        Progress = null;
        Phase = ReadyVersion is not null ? UpdatePhase.Ready : UpdatePhase.Failed;
    });

    /// <summary>A newer version this copy leaves to the player (portable, no signature, refused setup).</summary>
    public bool Manual() => Change(() =>
    {
        Checking = false;
        Progress = null;
        Phase = ReadyVersion is not null ? UpdatePhase.Ready : UpdatePhase.Available;
    });

    /// <summary>The check failed outright (no answer); a waiting update stays.</summary>
    public bool Failed() => Change(() =>
    {
        Checking = false;
        if (Phase is not (UpdatePhase.Ready or UpdatePhase.Downloading))
        {
            Phase = UpdatePhase.Failed;
            Progress = null;
        }
    });

    /// <summary>The install the previous run started did not happen.</summary>
    public bool InstallFailed(string version) => Change(() => InstallFailedVersion = version);

    /// <summary>The player dismissed the banner: hidden until a newer version is downloaded.</summary>
    public bool DismissBanner() => Change(() => DismissedVersion = ReadyVersion);

    /// <summary>The player chose to install the waiting version at exit; the banner goes too (no forced restart).</summary>
    public bool ChooseInstallAtExit() => Change(() =>
    {
        InstallAtExitVersion = ReadyVersion;
        DismissedVersion = ReadyVersion;
    });

    private bool Change(Action change)
    {
        var before = Snapshot();
        change();
        return before != Snapshot();
    }

    private (UpdatePhase, bool, DateTimeOffset?, UpdateProgress?, string?, string?, string?, string?) Snapshot() =>
        (Phase, Checking, LastChecked, Progress, ReadyVersion, InstallFailedVersion, DismissedVersion, InstallAtExitVersion);
}
