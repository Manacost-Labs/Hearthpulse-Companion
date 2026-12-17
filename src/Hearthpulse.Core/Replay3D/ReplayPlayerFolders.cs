namespace Hearthpulse.Core.Replay3D;

/// <summary>
/// Where the 3D replay's two folders are (<c>docs/replay-3d.md</c>): the player's page (built in the hearthpulse-replay
/// repository and copied next to the app) and the asset pack (built from the player's own Hearthstone files, never
/// shipped).
/// </summary>
public static class ReplayPlayerFolders
{
    /// <summary>The page every player folder has.</summary>
    public const string PlayerPage = "app.html";

    /// <summary>The file every pack folder has: which build of the pack is current.</summary>
    public const string PackIndex = "current.json";

    /// <summary>The pack under the data folder when neither the setting nor <c>HP_ASSETS_DIR</c> names one.</summary>
    public const string DataPackFolder = "replay-assets";

    /// <summary>
    /// The player's folder: <c>HEARTHPULSE_REPLAY_PLAYER</c>, else <c>replay-player</c> next to the app; null when it has
    /// no <c>app.html</c> (the app was built without the player).
    /// </summary>
    public static string? FindPlayer() =>
        FindPlayer(Environment.GetEnvironmentVariable("HEARTHPULSE_REPLAY_PLAYER"), AppContext.BaseDirectory);

    /// <summary>
    /// The asset pack: the folder chosen in Settings, else <c>HP_ASSETS_DIR</c>, else <c>replay-assets</c> in the data
    /// folder; the first of them with a <c>current.json</c>, or null.
    /// </summary>
    public static string? FindAssets(string? chosen) =>
        FindAssets(chosen, Environment.GetEnvironmentVariable("HP_ASSETS_DIR"), AppPaths.Root);

    /// <summary><see cref="FindPlayer()"/> with its inputs given (tests).</summary>
    internal static string? FindPlayer(string? fromEnvironment, string appFolder)
    {
        var folder = fromEnvironment is { Length: > 0 } custom ? custom : Path.Combine(appFolder, "replay-player");
        return Has(folder, PlayerPage) ? Path.GetFullPath(folder) : null;
    }

    /// <summary><see cref="FindAssets(string?)"/> with its inputs given (tests).</summary>
    internal static string? FindAssets(string? chosen, string? fromEnvironment, string dataFolder)
    {
        foreach (var folder in new[] { chosen, fromEnvironment, Path.Combine(dataFolder, DataPackFolder) })
        {
            if (folder is { Length: > 0 } && Has(folder, PackIndex))
            {
                return Path.GetFullPath(folder);
            }
        }

        return null;
    }

    /// <summary>Where a pack is looked for last, and where the build command puts it: <c>&lt;data&gt;\replay-assets</c>.</summary>
    public static string DefaultAssets => Path.Combine(AppPaths.Root, DataPackFolder);

    /// <summary>
    /// The pack's build command, run in the hearthpulse-replay checkout with Hearthstone and Battle.net closed
    /// (<c>docs/replay-3d.md</c>): the game folder the app knows (else a placeholder) and the pack folder filled in.
    /// </summary>
    public static string BuildCommand(string? hearthstone, string pack) =>
        $"uv run --project pipeline python -m hp_assets.build --game \"{(hearthstone is { Length: > 0 } game ? game : "<Hearthstone>")}\" "
        + $"--out \"{pack}\" --wiki-dir \"<Hearthpulse>{Path.DirectorySeparatorChar}src{Path.DirectorySeparatorChar}Hearthpulse.App{Path.DirectorySeparatorChar}Assets{Path.DirectorySeparatorChar}BgKeywords\"";

    /// <summary>Whether a folder is a pack: the check for a folder the player picks in Settings.</summary>
    public static bool IsPack(string folder) => Has(folder, PackIndex);

    // File.Exists is false for a path with characters a path cannot have (a hand-edited setting), it never throws.
    private static bool Has(string folder, string file) => File.Exists(Path.Combine(folder, file));
}
