#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Replay3D;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The 3D replay (<c>docs/replay-3d.md</c>): its local server, set by the host when the app was built with the player,
/// and Settings → Data → "3D replay", where the asset pack's folder is chosen.
/// </summary>
public sealed partial class MainViewModel
{
    private ReplayPlayerServer? _replayPlayer;
    private string? _replayAssetsFound;
    private string? _replayAssetsRefused;
    private bool _replayAssetsChecked;
    private int _replayAssetsCheck;
    private RelayCommand? _autoReplayAssets;

    /// <summary>
    /// The server of the 3D replay; null when the app has no player next to it, and then the match page has no
    /// "3D replay" button and Settings no card for it. The host owns and disposes it.
    /// </summary>
    public ReplayPlayerServer? ReplayPlayer
    {
        get => _replayPlayer;
        set
        {
            if (Set(ref _replayPlayer, value))
            {
                Raise(nameof(ShowReplayAssets));
                RaiseStageWatch();
                RefreshReplayAssets();
                PlanPreload();
            }
        }
    }

    /// <summary>Settings → Data shows the pack's card only in an app that can play the 3D replay.</summary>
    public bool ShowReplayAssets => _replayPlayer is not null;

    /// <summary>Where the pack is, or why there is none: under the card's buttons.</summary>
    public string ReplayAssetsStatus =>
        _replayAssetsRefused is { } refused ? Loc.F("Settings.Replay3D.NotPack", refused)
        : !_replayAssetsChecked ? string.Empty
        : _replayAssetsFound is { } found ? Loc.F("Settings.Replay3D.Found", found)
        : Settings.ReplayAssetsDir is { Length: > 0 } chosen ? Loc.F("Settings.Replay3D.ChosenMissing", chosen)
        : _replayPlayer?.SiteCache is { } cache ? Loc.F("Settings.Replay3D.Site", cache)
        : Loc.F("Settings.Replay3D.Missing", ReplayPlayerFolders.DefaultAssets);

    /// <summary>"Advanced: your own asset pack": the build command with this computer's folders.</summary>
    public string ReplayAssetsBuildCommand =>
        ReplayPlayerFolders.BuildCommand(Settings.HearthstonePath, ReplayPlayerFolders.DefaultAssets);

    /// <summary>A folder was chosen: "Find automatically" puts the search back.</summary>
    public bool ReplayAssetsChosen => Settings.ReplayAssetsDir is { Length: > 0 };

    /// <summary>Forgets the chosen folder: the pack is looked for in <c>HP_ASSETS_DIR</c>, then the data folder.</summary>
    public RelayCommand AutoReplayAssets => _autoReplayAssets ??= new RelayCommand(() =>
    {
        Settings.ReplayAssetsDir = null;
        SaveSettings(Settings);
        _replayAssetsRefused = null;
        RefreshReplayAssets();
    });

    /// <summary>The folder the player picked: kept when it is a pack (it has <c>current.json</c>), else refused with a line.</summary>
    public void SetReplayAssetsDir(string folder) => SetReplayAssetsDirAsync(folder).Forget("3D replay pack folder");

    internal async Task SetReplayAssetsDirAsync(string folder)
    {
        if (!await Background.RunAsync(() => ReplayPlayerFolders.IsPack(folder)).ConfigureAwait(true))
        {
            _replayAssetsRefused = folder;
            Raise(nameof(ReplayAssetsStatus));
            return;
        }

        _replayAssetsRefused = null;
        Settings.ReplayAssetsDir = folder;
        SaveSettings(Settings);
        await RefreshReplayAssetsAsync().ConfigureAwait(true);
    }

    /// <summary>Looks for the pack again (off the UI thread) and says where it is.</summary>
    public void RefreshReplayAssets() => RefreshReplayAssetsAsync().Forget("3D replay pack check");

    private async Task RefreshReplayAssetsAsync()
    {
        var check = ++_replayAssetsCheck;
        var chosen = Settings.ReplayAssetsDir;
        var found = await Background.RunAsync(() => ReplayPlayerFolders.FindAssets(chosen)).ConfigureAwait(true);
        if (check != _replayAssetsCheck)
        {
            return;
        }

        _replayAssetsFound = found;
        _replayAssetsChecked = true;
        Raise(nameof(ReplayAssetsStatus));
        Raise(nameof(ReplayAssetsChosen));
        Raise(nameof(ReplayAssetsBuildCommand));
        Raise(nameof(ShowReplayPack));
        RaiseStageWatch();
    }

    /// <summary>
    /// The opened game's file for the 3D replay: a History game's in Recent (Saved when trimmed, looked up on the click),
    /// a library file on its shelf. An imported file is not served.
    /// </summary>
    internal static (ReplayShelf Shelf, string? Name) Replay3DFileOf(string key, string? replay)
    {
        if (!key.StartsWith(Core.Replay.MatchPage.FileKeyPrefix, StringComparison.Ordinal))
        {
            return (ReplayShelf.Recent, replay);
        }

        var rest = key[Core.Replay.MatchPage.FileKeyPrefix.Length..];
        var slash = rest.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && Enum.TryParse<ReplayShelf>(rest[..slash], out var shelf) ? (shelf, rest[(slash + 1)..]) : (ReplayShelf.Imported, null);
    }
}
