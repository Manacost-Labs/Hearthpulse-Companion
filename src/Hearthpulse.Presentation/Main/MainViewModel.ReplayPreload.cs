#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Report;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main.Report;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay3D;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The 3D board's base downloaded ahead (<c>docs/replay-3d.md</c>, "Downloaded ahead"): the files the board needs to open
/// (the pack's <c>core</c>, about 75 MB) of the site's build, once per build, in the background. It starts only after the
/// app has been idle a while and never while Hearthstone is in a game; a game that starts meanwhile pauses it. Card art
/// stays on demand. Settings → Data shows where it stands, its size on disk and "Download now".
/// </summary>
public sealed partial class MainViewModel
{
    private ReplaySitePack? _preloadSite;
    private CancellationTokenSource? _preloadStop;
    private SynchronizationContext? _preloadUi;
    private ReplayPackStatus _packStatus;
    private long _packBytes = -1;
    private bool _packForRender;
    private RelayCommand? _downloadReplayPack;

    /// <summary>How long the app is left alone before the download starts by itself (shorter in tests).</summary>
    internal TimeSpan PreloadIdle { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>While Hearthstone is in a game the download waits; this often it looks again before it starts.</summary>
    internal TimeSpan PreloadGameCheck { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>Settings shows the download ahead only when the board reads the site's pack (no pack of the player's own).</summary>
    public bool ShowReplayPack => _packForRender || (_preloadSite is not null && _replayAssetsChecked && _replayAssetsFound is null);

    /// <summary>"Ready", "Downloading 40%", "Waits for the game to end: 40%", "Not downloaded", "Failed".</summary>
    public string ReplayPackStateText => _packStatus.State switch
    {
        ReplayPackState.Ready => Loc.T("Settings.Replay3D.PackReady"),
        ReplayPackState.Downloading => Loc.F("Settings.Replay3D.PackDownloading", _packStatus.Percent),
        ReplayPackState.Paused => Loc.F("Settings.Replay3D.PackPaused", _packStatus.Percent),
        ReplayPackState.Failed => Loc.T("Settings.Replay3D.PackFailed"),
        ReplayPackState.Unavailable => Loc.T("Settings.Replay3D.PackUnavailable"),
        _ => Loc.T("Settings.Replay3D.PackNotDownloaded"),
    };

    /// <summary>The download is on (or waits for a game to end): its bar shows.</summary>
    internal bool ReplayPackReady => _packStatus.State == ReplayPackState.Ready;

    public bool ReplayPackBusy => _packStatus.State is ReplayPackState.Downloading or ReplayPackState.Paused;

    /// <summary>"Download now" shows while no download is on and the base is not there yet.</summary>
    public bool CanDownloadReplayPack => (_preloadSite is not null || _packForRender) && _packStatus.State is ReplayPackState.NotDownloaded or ReplayPackState.Failed or ReplayPackState.Unavailable;

    /// <summary>How much of the board's base is checked, 0 to 100.</summary>
    public int ReplayPackProgress => _packStatus.Percent;

    /// <summary>The cache's size on disk; empty until measured.</summary>
    public string ReplayPackSize => _packBytes < 0 ? string.Empty : Loc.F("Settings.Replay3D.PackSize", ReportProblemViewModel.SizeText(_packBytes));

    /// <summary>"Download now": the board's base at once (it still waits while Hearthstone is in a game).</summary>
    public RelayCommand DownloadReplayPack => _downloadReplayPack ??= new RelayCommand(
        () => PreloadNowAsync(_preloadStop?.Token ?? CancellationToken.None).Forget("3D replay pack download"));

    /// <summary>The server changed (the host set it): the site's pack, when there is one, is downloaded after a while.</summary>
    private void PlanPreload()
    {
        if (_preloadSite is { } old)
        {
            old.StatusChanged -= OnPackStatus;
        }

        _preloadStop?.Cancel();
        _preloadStop?.Dispose();
        _preloadStop = null;
        _preloadSite = _replayPlayer?.Site;
        _preloadUi = SynchronizationContext.Current;
        if (_preloadSite is not { } site)
        {
            RaisePack();
            return;
        }

        site.StatusChanged += OnPackStatus;
        _packStatus = site.Status;
        RaisePack();
        MeasurePackAsync().Forget("3D replay pack size");
        _preloadStop = new CancellationTokenSource();
        PreloadLaterAsync(_preloadStop.Token).Forget("3D replay pack download");
    }

    /// <summary>While the site has no pack yet, the download is put off this long and tried again (shorter in tests).</summary>
    internal TimeSpan PreloadNotYet { get; set; } = TimeSpan.FromHours(2);

    /// <summary>
    /// After the app was idle a while and outside a game, the download ahead; never during a game. While the site has
    /// not published its pack (<see cref="ReplayPackState.Unavailable"/>) it is put off and tried again, quietly.
    /// </summary>
    internal async Task PreloadLaterAsync(CancellationToken stop)
    {
        try
        {
            var wait = PreloadIdle;
            do
            {
                await Task.Delay(wait, stop).ConfigureAwait(true);
                while (InGame)
                {
                    await Task.Delay(PreloadGameCheck, stop).ConfigureAwait(true);
                }

                await PreloadNowAsync(stop).ConfigureAwait(true);
                wait = PreloadNotYet;
            }
            while (_preloadSite?.Status.State == ReplayPackState.Unavailable);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The server went (the app closes, or another was set).
        }
    }

    private async Task PreloadNowAsync(CancellationToken stop)
    {
        if (_preloadSite is not { } site || _replayPlayer is not { } server)
        {
            return;
        }

        // A pack of the player's own is what the board reads: nothing to download.
        if (!await Background.RunAsync(() => server.UsesSitePack).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            await site.PreloadAsync(() => _inGame, stop).ConfigureAwait(true);
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            return;
        }

        await MeasurePackAsync().ConfigureAwait(true);
    }

    private async Task MeasurePackAsync()
    {
        if (_preloadSite is not { } site)
        {
            return;
        }

        var bytes = await Background.RunAsync(site.DiskBytes).ConfigureAwait(true);
        if (ReferenceEquals(site, _preloadSite))
        {
            _packBytes = bytes;
            Raise(nameof(ReplayPackSize));
        }
    }

    /// <summary>The pack's status from the download's thread, shown on the UI's.</summary>
    private void OnPackStatus(ReplayPackStatus status)
    {
        void Show()
        {
            _packStatus = status;
            RaisePack();
        }

        if (_preloadUi is { } ui && SynchronizationContext.Current != ui)
        {
            ui.Post(_ => Show(), null);
        }
        else
        {
            Show();
        }
    }

    /// <summary>
    /// For the render check, whose board reads a pack of the player's own (so Settings has no row for the site's): the
    /// row as it stands at <paramref name="status"/> with <paramref name="bytes"/> on disk.
    /// </summary>
    internal void ShowPackForRender(ReplayPackStatus status, long bytes)
    {
        _packForRender = true;
        _packStatus = status;
        _packBytes = bytes;
        RaisePack();
    }

    private void RaisePack()
    {
        Raise(nameof(ShowReplayPack));
        Raise(nameof(ReplayPackStateText));
        Raise(nameof(ReplayPackBusy));
        Raise(nameof(CanDownloadReplayPack));
        Raise(nameof(ReplayPackProgress));
        Raise(nameof(ReplayPackSize));
        RaiseStageWatch();
    }
}
