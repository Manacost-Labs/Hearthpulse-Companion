using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Updates;

namespace Hearthpulse.UI;

public sealed partial class AppHost
{
    /// <summary>
    /// Looks for a newer release shortly after startup and every six hours after that. With automatic updates on, a
    /// new version is downloaded (<see cref="UpdateService.ReadyText(UpdateInfo)"/> says how it installs here); with
    /// them off, it is only told (and "Check now" still downloads it). The switch is read before each check. Called
    /// once at start: it also reads how the install the previous run started went, and a failure is told once, in a
    /// notification and in About.
    /// Off-screen renders and phones run no checks.
    /// </summary>
    private void StartUpdateChecks()
    {
        if (_rendering)
        {
            return;
        }

        if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS())
        {
            Main.SetUpdateStatus(() => Loc.T("Host.Update.Off"));
            return;
        }

        if (UpdateService.TakeInstallReport() is { Succeeded: false } report)
        {
            Main.SetInstallFailed(report.Version, report.Message);
            Notification?.Invoke(Loc.T("Host.Update.InstallFailedTitle"), report.Message());
        }

        if (!Settings.AutoUpdate)
        {
            Main.SetUpdateStatus(() => Loc.T("Host.Update.Off"));
        }

        Main.SetLastChecked(UpdateService.LastCheckTime());

        // The loop reports a version once (again only for a newer one), so each notification below is once a version;
        // results of a check, "Check now" included, go only to the status line.
        var callbacks = new UpdateCallbacks(
            // The portable version and an AppImage never install anything: they only say a new version is out. So
            // does any copy with automatic updates off.
            Available: info =>
            {
                if (info.IsPreview)
                {
                    Notification?.Invoke(Loc.T("Host.Update.AvailableTitle"), Loc.F("Host.Update.AvailablePortable", $"{info.Channel} {info.Version}"));
                    return;
                }

                Dispatcher.UIThread.Post(() =>
                {
                    Main.SetReleaseNotes(info.Version, info.Notes, info.PageUrl);
                    Main.SetUpdateDownload(info.Version, info.PageUrl);
                });
                var text = UpdateService.Delivery != UpdateDelivery.NotifyOnly ? "Host.Update.AvailableOff"
                    : UpdateService.IsAppImage ? "Host.Update.AvailableAppImage" : "Host.Update.AvailablePortable";
                Notification?.Invoke(Loc.T("Host.Update.AvailableTitle"), Loc.F(text, info.Version));
            },
            Staged: info =>
            {
                _stagedUpdate = info;
                Dispatcher.UIThread.Post(() =>
                {
                    Main.SetUpdateReady(info.Version, () => UpdateService.ReadyText(info),
                        opensPackage: UpdateService.Delivery == UpdateDelivery.SystemInstaller);
                    Main.SetReleaseNotes(info.Version, info.Notes, info.PageUrl);
                });
                // What follows differs per install: at exit, or a system installer that asks for the password.
                Notification?.Invoke(Loc.T("Host.Update.ReadyTitle"), UpdateService.ReadyText(info));
            },
            // A failed check: About only, with "Retry".
            Failed: status => Dispatcher.UIThread.Post(() => Main.UpdateCheckFailed(status)),
            Checked: check => Dispatcher.UIThread.Post(() => Main.UpdateCheckFinished(check)),
            // Unverifiable file or a version left to a manual install: About, with a clear "Download".
            Manual: (info, status) => Dispatcher.UIThread.Post(() =>
            {
                Main.SetUpdateManual(info.Version, info.PageUrl, status);
                Main.SetReleaseNotes(info.Version, info.Notes, info.PageUrl);
            }),
            // The download's progress bar in About.
            Progress: progress => Dispatcher.UIThread.Post(() => Main.SetUpdateProgress(progress)),
            // A download or signature fetch cut off on the way: About, with "Retry" and the release page.
            Retry: (info, status) => Dispatcher.UIThread.Post(() =>
            {
                Main.SetUpdateRetry(info.Version, info.PageUrl, status);
                Main.SetReleaseNotes(info.Version, info.Notes, info.PageUrl);
            }));
        // "Install on exit": at close, a package that needs the system installer is opened there (Windows and a
        // writable AppImage/tar.gz install by themselves at every exit).
        Main.InstallAtExitRequested += () => Diag.Info($"Update: the player chose to install {Main.InstallAtExitVersion} at exit.");
        Main.UpdateCheckRequested += () =>
        {
            if (!_updateTrigger.Request())
            {
                Main.UpdateCheckRefused(_updateTrigger.RefusalMessage);
            }
        };
        _updateLoop.Start(stop => UpdateService.WatchAsync(Http, UpdateService.NotifyOnly, () => Settings.AutoUpdate, callbacks, _updateTrigger, () => Settings.PreviewChannel, stop));
    }

    /// <summary>The "Update ready" chip: install the downloaded update now. Windows, a Linux AppImage and a writable
    /// tar.gz install restart into the new version; a .deb/.rpm/.pkg (or a folder only root can write) goes to the OS
    /// installer.</summary>
    private void OnInstallUpdateRequested()
    {
        if (_stagedUpdate is null)
        {
            return;
        }

        StopUpdateLoop();
        // Read after the loop has stopped: the newest staged version, whose file nothing deletes any more.
        if (_stagedUpdate is not { } staged)
        {
            return;
        }

        if (UpdateService.ApplyStaged(staged, relaunch: true))
        {
            _stagedUpdate = null;
            ExitRequested?.Invoke();
            return;
        }

        if (!OperatingSystem.IsWindows() && UpdateService.StagedFileMatches(staged))
        {
            UpdateService.OpenInstaller(UpdateService.StagedPath(staged));
        }
    }

    /// <summary>Stops the update loop and waits for it (bounded) before a staged update is installed: a download still
    /// running would otherwise replace the staged file under the installer. The loop stays off for this run.</summary>
    private void StopUpdateLoop()
    {
        if (!_updateLoop.Stop(UpdateLoop.StopWait))
        {
            Diag.Info($"Update: the update loop did not end within {UpdateLoop.StopWait.TotalSeconds:0} s; installing anyway.");
        }
    }
}
