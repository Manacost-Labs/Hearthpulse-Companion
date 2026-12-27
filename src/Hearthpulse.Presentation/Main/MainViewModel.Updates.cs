#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Updates;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// Updates (TASK-2026-11-09-update-delivery): the "Update ready" chip, the status line in Settings → About, "Check now"
/// and "What's new". The view model takes strings, <see cref="Uri"/> and text makers only; the host wires it to
/// <see cref="UpdateService"/>.
/// </summary>
/// <remarks>
/// Status order: a running check shows "Checking…"; a failed install from the previous run stays until a newer version
/// is downloaded; a downloaded update is not overwritten by a later failure or "up to date"; otherwise the last result.
/// </remarks>
public sealed partial class MainViewModel
{
    /// <summary>The player asked to install a downloaded update right away (the app installs it and restarts).</summary>
    public event Action? UpdateRequested;

    public bool StableChannel { get => Settings.PreviewChannel == PreviewChannel.Stable; set => ChooseChannel(value, PreviewChannel.Stable); }
    public bool BetaChannel { get => Settings.PreviewChannel == PreviewChannel.Beta; set => ChooseChannel(value, PreviewChannel.Beta); }
    public bool NightlyChannel { get => Settings.PreviewChannel == PreviewChannel.Nightly; set => ChooseChannel(value, PreviewChannel.Nightly); }

    private void ChooseChannel(bool selected, PreviewChannel channel)
    {
        if (!selected || Settings.PreviewChannel == channel)
        {
            return;
        }

        Settings.PreviewChannel = channel;
        SavePreference();
        Raise(nameof(StableChannel));
        Raise(nameof(BetaChannel));
        Raise(nameof(NightlyChannel));
        Raise(nameof(UpdateChannelText));
        ClearPreview();
    }

    private bool _previewShown;

    private void ClearPreview()
    {
        if (_previewShown)
        {
            _previewShown = false;
            SetUpdateDownload(null, null);
            SetReleaseNotes(string.Empty, null, null);
            SetUpdateStatus(string.Empty);
        }
    }


    /// <summary>The player pressed "Check now"; the host asks the update loop and reports back with
    /// <see cref="UpdateCheckRefused"/> or <see cref="UpdateCheckFinished"/>.</summary>
    public event Action? UpdateCheckRequested;

    private bool _updateReady;
    private string? _updateVersion;
    private Func<string>? _updateReadyText;
    private string? _downloadVersion;
    private Uri? _downloadPage;
    private RelayCommand? _downloadUpdate;
    private Func<string>? _updateStatus;
    private bool _updateChecking;
    private string? _installFailedVersion;
    private Func<string>? _installFailed;
    private RelayCommand? _checkUpdatesNow;

    private string? _notesVersion;
    private string? _notesText;
    private Uri? _notesPage;
    private bool _notesExpanded;
    private RelayCommand? _toggleReleaseNotes;
    private RelayCommand? _openReleasePage;

    /// <summary>A newer version has been downloaded: it installs by itself when Hearthpulse closes.</summary>
    public bool UpdateReady
    {
        get => _updateReady;
        private set => Set(ref _updateReady, value);
    }

    /// <summary>The downloaded update in a sentence that says how it installs on this copy; built on read so it
    /// follows a language change.</summary>
    public string UpdateText => _updateReadyText?.Invoke() ?? string.Empty;

    public RelayCommand InstallUpdate { get; }

    /// <summary>A package or manual archive opens outside this app, without an automatic restart.</summary>
    public bool OpensUpdatePackage { get; private set; }

    /// <summary>Tells the dashboard that a downloaded update is waiting; <paramref name="text"/> says what installs it
    /// here (<see cref="UpdateService.ReadyText(UpdateInfo)"/>). A newer one replaces it.</summary>
    public void SetUpdateReady(string version, Func<string> text, bool opensPackage = false)
    {
        _updateVersion = version;
        _updateReadyText = text;
        OpensUpdatePackage = opensPackage;
        Raise(nameof(OpensUpdatePackage));
        _updateStatus = null;
        Raise(nameof(UpdateText));
        _flow.Staged(version);
        UpdateReady = true;
        if (_downloadVersion is not null && UpdateService.CompareVersions(version, _downloadVersion) >= 0)
        {
            SetUpdateDownload(null, null);
        }

        Raise(nameof(UpdateStatus));
        RaiseFlow();
    }

    /// <summary>What this installation can do automatically, independently of the current download.</summary>
    internal UpdateDelivery Delivery { get; init; } = UpdateService.Delivery;

    public bool CanAutoUpdate => Delivery != UpdateDelivery.NotifyOnly;
    public string AutoUpdateLabel => Loc.T(Delivery == UpdateDelivery.SystemInstaller ? "Settings.App.DownloadUpdates" : "Settings.App.AutoUpdate");

    /// <summary>The AutoUpdate switch's tooltip: what an update does on this copy (installs at exit, opens the system
    /// installer, or only tells).</summary>
    public string AutoUpdateTip => Delivery switch
    {
        UpdateDelivery.SystemInstaller => Loc.T("Settings.App.AutoUpdateTipInstaller"),
        UpdateDelivery.NotifyOnly => Loc.T("Settings.App.AutoUpdateTipNotify"),
        _ => Loc.T("Settings.App.AutoUpdateTip"),
    };

    // ---- "Download" ------------------------------------------------------------------------------

    /// <summary>A newer version is out that will not install by itself (a portable copy, automatic updates off, no
    /// valid signature, a failed download, failed installs): Settings → About offers its release page.
    /// <paramref name="version"/> null hides the button; <paramref name="page"/> null opens the newest release.</summary>
    public void SetUpdateDownload(string? version, Uri? page)
    {
        _downloadVersion = version;
        _downloadPage = version is null ? null : page ?? UpdateService.ReleasesPage;
        Raise(nameof(DownloadUpdateShown));
        Raise(nameof(DownloadUpdateText));
    }

    /// <summary>The "Download" button shows.</summary>
    public bool DownloadUpdateShown => _downloadVersion is not null;

    /// <summary>"Download 0.16.0"; built on read so it follows a language change.</summary>
    public string DownloadUpdateText => _downloadVersion is null ? string.Empty : Loc.F("Settings.About.Download", _downloadVersion);

    /// <summary>The "Download" tooltip: a portable, macOS or Linux copy that never installs by itself says so plainly.</summary>
    public string DownloadUpdateTip => Delivery == UpdateDelivery.NotifyOnly
        ? Loc.T("Settings.About.DownloadManualTip")
        : Loc.T("Settings.About.DownloadTip");

    /// <summary>Opens the release page of the version to download.</summary>
    public RelayCommand DownloadUpdate => _downloadUpdate ??= new RelayCommand(() =>
    {
        if (_downloadPage is { } page)
        {
            OpenBrowser(page);
        }
    });

    /// <summary>The update line for Settings → About (checking, failed install, downloaded, last result).</summary>
    public string UpdateStatus
    {
        get
        {
            if (UpdateChecking)
            {
                return Loc.T("Settings.About.Checking");
            }

            if (_installFailed is not null && (!UpdateReady || _updateVersion == _installFailedVersion))
            {
                return _installFailed();
            }

            if (UpdateReady)
            {
                return UpdateText;
            }

            return _updateStatus?.Invoke() ?? Loc.T("Main.Update.NotChecked");
        }
    }

    /// <summary>Shows what the last update check found.</summary>
    public void SetUpdateStatus(string status) => SetUpdateStatus(() => status);

    /// <summary>The update status as a text maker: a language switch shows it again in the new language. While a
    /// downloaded update waits, the line keeps saying so (a later failure or "up to date" changes nothing visible).
    /// A failure also ends a running "Check now": the round is over even when it never reported its check.</summary>
    public void SetUpdateStatus(Func<string> status)
    {
        _updateStatus = status;
        UpdateChecking = false;
        Raise(nameof(UpdateStatus));
    }

    /// <summary>The install the previous run started did not happen: the same text as its notification, in the status
    /// line until a newer version is downloaded.</summary>
    public void SetInstallFailed(string version, Func<string> message)
    {
        _installFailedVersion = version;
        _installFailed = message;
        _flow.InstallFailed(version);
        Raise(nameof(UpdateStatus));
    }

    /// <summary>The running version, for Settings → About.</summary>
    public string VersionText => $"Hearthpulse {UpdateService.CurrentVersion}";

    // ---- "Check now" ---------------------------------------------------------------------------

    /// <summary>"Check now" exists on desktops; phones get updates from their store.</summary>
    public bool UpdateCheckSupported => !OperatingSystem.IsAndroid() && !OperatingSystem.IsIOS();

    /// <summary>A check the player asked for is running.</summary>
    public bool UpdateChecking
    {
        get => _updateChecking;
        private set
        {
            if (Set(ref _updateChecking, value))
            {
                Raise(nameof(CanCheckUpdates));
                Raise(nameof(UpdateStatus));
                Raise(nameof(UpdateRetryShown));
            }
        }
    }

    /// <summary>The "Check now" button is enabled: nothing is running.</summary>
    public bool CanCheckUpdates => UpdateCheckSupported && !UpdateChecking;

    /// <summary>"Check now": shows "Checking…" at once and asks the host; works with automatic updates off.</summary>
    public RelayCommand CheckUpdatesNow => _checkUpdatesNow ??= new RelayCommand(() =>
    {
        if (!CanCheckUpdates || UpdateCheckRequested is null)
        {
            return;
        }

        _flow.BeginCheck();
        UpdateChecking = true;
        UpdateCheckRequested.Invoke();
    });

    /// <summary>The loop refused the check (GitHub's limit, a check moments ago): its reason in the status line and the
    /// button back. Nothing was sent. The reason is read once, now: the trigger's text changes with its next answer.</summary>
    public void UpdateCheckRefused(Func<string> reason)
    {
        var text = reason();
        _updateStatus = () => text;
        _flow.Refused();
        UpdateChecking = false;
        Raise(nameof(UpdateStatus));
    }

    /// <summary>A check finished (automatic or asked for): its sentence in the status line and the button back.</summary>
    public void UpdateCheckFinished(Func<string> message)
    {
        _updateStatus = message;
        _flow.Refused();
        UpdateChecking = false;
        Raise(nameof(UpdateStatus));
    }

    // ---- "What's new" ---------------------------------------------------------------------------

    /// <summary>The newer version's release notes; <paramref name="notes"/> null hides the block, <paramref name="page"/>
    /// null hides the GitHub link. A new version folds the notes again.</summary>
    public void SetReleaseNotes(string version, string? notes, Uri? page)
    {
        if (_notesVersion != version)
        {
            ReleaseNotesExpanded = false;
        }

        _notesVersion = version;
        _notesText = string.IsNullOrWhiteSpace(notes) ? null : notes;
        _notesPage = page;
        Raise(nameof(HasReleaseNotes));
        Raise(nameof(ReleaseNotesTitle));
        Raise(nameof(ReleaseNotesToggleName));
        Raise(nameof(ReleaseNotesText));
        Raise(nameof(HasReleasePage));
        Raise(nameof(ReleaseNotesShown));
        Raise(nameof(ReleasePageShown));
    }

    /// <summary>A newer version has notes to show.</summary>
    public bool HasReleaseNotes => _notesText is not null;

    /// <summary>"What's new in 0.15.0"; built on read so it follows a language change (the notes stay English).</summary>
    public string ReleaseNotesTitle => _notesVersion is null ? string.Empty : Loc.F("Settings.About.WhatsNew", _notesVersion);

    /// <summary>The "What's new" link's accessible name with its state ("…, collapsed" / "…, expanded"), since the link
    /// and its chevron alone do not tell a screen reader whether the notes are open.</summary>
    public string ReleaseNotesToggleName => _notesVersion is null
        ? string.Empty
        : Loc.F(ReleaseNotesExpanded ? "Settings.About.WhatsNewExpanded" : "Settings.About.WhatsNewCollapsed", _notesVersion);

    /// <summary>The notes as plain text (Core cuts them to 1500 characters).</summary>
    public string ReleaseNotesText => _notesText ?? string.Empty;

    /// <summary>The release has a page on GitHub to open.</summary>
    public bool HasReleasePage => _notesPage is not null;

    /// <summary>The notes are unfolded.</summary>
    public bool ReleaseNotesExpanded
    {
        get => _notesExpanded;
        private set
        {
            if (Set(ref _notesExpanded, value))
            {
                Raise(nameof(ReleaseNotesShown));
                Raise(nameof(ReleasePageShown));
                Raise(nameof(ReleaseNotesGlyph));
                Raise(nameof(ReleaseNotesToggleName));
            }
        }
    }

    /// <summary>The notes' text shows: there are notes and they are unfolded.</summary>
    public bool ReleaseNotesShown => HasReleaseNotes && ReleaseNotesExpanded;

    /// <summary>"All changes on GitHub" shows: the notes are unfolded and the release has a page.</summary>
    public bool ReleasePageShown => ReleaseNotesShown && HasReleasePage;

    /// <summary>MDI chevron after the "What's new" link: down while folded, up while unfolded.</summary>
    public string ReleaseNotesGlyph => ReleaseNotesExpanded ? "\U000F0143" : "\U000F0140";

    /// <summary>Folds or unfolds the notes.</summary>
    public RelayCommand ToggleReleaseNotes => _toggleReleaseNotes ??= new RelayCommand(() => ReleaseNotesExpanded = !ReleaseNotesExpanded);

    /// <summary>Opens the release page in the browser.</summary>
    public RelayCommand OpenReleasePage => _openReleasePage ??= new RelayCommand(() =>
    {
        if (_notesPage is { } page)
        {
            OpenBrowser(page);
        }
    });

    /// <summary>The browser call, swapped in tests.</summary>
    internal Func<Uri, bool> OpenBrowser { get; set; } = SystemBrowser.Open;

    // ---- The update flow: progress, retry, last check, banner, install at exit ----------------------

    /// <summary>The player chose "Install on exit" for the downloaded version: the host installs it when the app
    /// closes (macOS and Linux open their installer then).</summary>
    public event Action? InstallAtExitRequested;

    /// <summary>The banner's "What's new": the views open Settings → About, where the notes are unfolded.</summary>
    public event Action? WhatsNewRequested;

    private readonly UpdateFlow _flow = new();
    private RelayCommand? _retryUpdate;
    private RelayCommand? _dismissUpdateBanner;
    private RelayCommand? _installUpdateAtExit;
    private RelayCommand? _showWhatsNew;

    /// <summary>Where the update stands (shared state machine, <see cref="UpdateFlow"/>).</summary>
    public UpdatePhase UpdatePhase => _flow.Phase;

    /// <summary>A newer version is downloading: About shows the progress bar.</summary>
    public bool UpdateDownloading => _flow.Phase == UpdatePhase.Downloading;

    /// <summary>Download progress, 0–1 (the bars' range); 0 while the size is unknown.</summary>
    public double UpdateProgressValue => _flow.Progress?.Fraction ?? 0;

    /// <summary>The server sent no size: the bar runs without a value.</summary>
    public bool UpdateProgressIndeterminate => _flow.Progress is { Fraction: null };

    /// <summary>"Downloading 0.16.0: 12.4 of 80.1 MB"; built on read so it follows a language change.</summary>
    public string UpdateProgressText
    {
        get
        {
            if (_flow.Progress is not { } progress)
            {
                return string.Empty;
            }

            var received = Megabytes(progress.Received);
            return progress.Total is { } total and > 0
                ? Loc.F("Settings.About.Downloading", progress.Version, received, Megabytes(total))
                : Loc.F("Settings.About.DownloadingUnknown", progress.Version, received);
        }
    }

    private static string Megabytes(long bytes) =>
        (bytes / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.CurrentCulture);

    /// <summary>The update loop reports how far a download is (any thread marshals here first).</summary>
    public void SetUpdateProgress(UpdateProgress progress)
    {
        if (_flow.Downloading(progress))
        {
            RaiseFlow();
        }
    }

    /// <summary>The download or signature fetch of <paramref name="version"/> failed on the way: the reason in the
    /// status line, "Retry" and the release page as the way around it.</summary>
    public void SetUpdateRetry(string version, Uri? page, Func<string> reason)
    {
        SetUpdateDownload(version, page);
        _flow.DownloadFailed();
        SetUpdateStatus(reason);
        RaiseFlow();
    }

    /// <summary>The check failed outright (no answer from GitHub nor from the fallback feed): the reason and "Retry".</summary>
    public void UpdateCheckFailed(Func<string> reason)
    {
        _flow.Failed();
        SetUpdateStatus(reason);
        RaiseFlow();
    }

    /// <summary>A newer version this copy leaves to the player (portable, macOS/Linux without a package to open, a refused
    /// setup): the reason and a clear "Download".</summary>
    public void SetUpdateManual(string version, Uri? page, Func<string> reason)
    {
        SetUpdateDownload(version, page);
        _flow.Manual();
        SetUpdateStatus(reason);
        RaiseFlow();
    }

    /// <summary>A check finished with its outcome and time: the sentence, the phase and "Last check".</summary>
    public void UpdateCheckFinished(UpdateCheck check)
    {
        if (check.Update is { IsPreview: true } preview && preview.Channel == Settings.PreviewChannel && !UpdateReady)
        {
            _previewShown = true;
            SetReleaseNotes(preview.Version, preview.Notes, preview.PageUrl);
            SetUpdateDownload(preview.Version, preview.PageUrl);
        }
        else
        {
            ClearPreview();
        }

        _flow.Checked(check.Outcome, check.CheckedAt);
        UpdateCheckFinished(check.Text);
        RaiseFlow();
    }

    /// <summary>The saved moment of the last check, read at start.</summary>
    public void SetLastChecked(DateTimeOffset? at)
    {
        if (_flow.Restore(at))
        {
            Raise(nameof(LastCheckText));
        }
    }

    /// <summary>"Last check: 17.12.2026 14:05" in the player's time and language; "never" before the first one.</summary>
    public string LastCheckText => _flow.LastChecked is { } at
        ? Loc.F("Settings.About.LastCheck", at.ToLocalTime().ToString("g", Loc.DateCulture))
        : Loc.T("Settings.About.LastCheckNever");

    /// <summary>The selected notification channel. Stable updates are checked first.</summary>
    public string UpdateChannelText => Loc.F("Settings.About.Channel", Settings.PreviewChannel switch
    {
        PreviewChannel.Beta => "Beta",
        PreviewChannel.Nightly => "Nightly",
        _ => Loc.T("Settings.About.ChannelStable"),
    });

    /// <summary>"Retry" shows: the last round failed and no update waits.</summary>
    public bool UpdateRetryShown => UpdateCheckSupported && _flow.Phase == UpdatePhase.Failed && !UpdateChecking;

    /// <summary>"Retry": the same as "Check for updates" (a failed round lets the loop ask again at once).</summary>
    public RelayCommand RetryUpdate => _retryUpdate ??= new RelayCommand(() => CheckUpdatesNow.Execute(null));

    /// <summary>"Update ready — restart" shows in the top bar: an update waits and the player has not dismissed it.</summary>
    public bool UpdateBannerShown => UpdateReady && _flow.BannerShown;

    /// <summary>Hides the banner until a newer version is downloaded; the update still waits in About.</summary>
    public RelayCommand DismissUpdateBanner => _dismissUpdateBanner ??= new RelayCommand(() =>
    {
        if (_flow.DismissBanner())
        {
            RaiseFlow();
        }
    });

    /// <summary>The waiting update installs at exit on the player's word (no restart now).</summary>
    public bool UpdateInstallsAtExit => _flow.InstallsAtExit;

    // The download loop can replace the staged file before its notification reaches the UI thread.
    public string? InstallAtExitVersion => _flow.InstallsAtExit ? _flow.ReadyVersion : null;

    /// <summary>"Restart now" / "Install on exit" show in About: an update waits.</summary>
    public bool UpdateActionsShown => UpdateReady;

    /// <summary>"Version 0.16.0 installs when you close Hearthpulse." once the player chose it.</summary>
    public string InstallAtExitText => _flow.InstallsAtExit && _updateVersion is { } version
        ? Loc.F(OpensUpdatePackage ? "Settings.About.OpenAtExitChosen" : "Settings.About.InstallAtExitChosen", version)
        : string.Empty;

    /// <summary>"Install on exit": remembered for this version, the banner goes, the host installs at close.</summary>
    public RelayCommand InstallUpdateAtExit => _installUpdateAtExit ??= new RelayCommand(() =>
    {
        if (!UpdateReady || !_flow.ChooseInstallAtExit())
        {
            return;
        }

        RaiseFlow();
        InstallAtExitRequested?.Invoke();
    });

    /// <summary>The banner's "What's new": unfolds the notes and asks the view to open Settings → About.</summary>
    public RelayCommand ShowWhatsNew => _showWhatsNew ??= new RelayCommand(() =>
    {
        ReleaseNotesExpanded = true;
        WhatsNewRequested?.Invoke();
    });

    private void RaiseFlow()
    {
        Raise(nameof(UpdatePhase));
        Raise(nameof(UpdateDownloading));
        Raise(nameof(UpdateProgressValue));
        Raise(nameof(UpdateProgressIndeterminate));
        Raise(nameof(UpdateProgressText));
        Raise(nameof(LastCheckText));
        Raise(nameof(UpdateRetryShown));
        Raise(nameof(UpdateBannerShown));
        Raise(nameof(UpdateInstallsAtExit));
        Raise(nameof(UpdateActionsShown));
        Raise(nameof(InstallAtExitText));
    }
}
