using Hearthpulse.Core;
using Hearthpulse.Core.Replay3D;

namespace Hearthpulse.UI;

/// <summary>The 3D replay's local server (docs/replay-3d.md); disposed with the host.</summary>
public sealed partial class AppHost
{
    private ReplayPlayerServer? _replayPlayer;

    /// <summary>
    /// Only when the app was built with the player next to it (replay-player; not on mobile). The server listens only
    /// once a window or the browser asks for a page.
    /// </summary>
    private void StartReplayPlayer()
    {
        if (ReplayPlayerFolders.FindPlayer() is null)
        {
            Diag.Info("3D replay: no player next to the app");
            return;
        }

        var main = Main;
        // Without a pack of the player's own, the site's pack through <data>\replay-cache.
        _replayPlayer = ReplayPlayerServer.ForApp(() => main.Settings.ReplayAssetsDir, Http);
        main.ReplayPlayer = _replayPlayer;
    }
}
