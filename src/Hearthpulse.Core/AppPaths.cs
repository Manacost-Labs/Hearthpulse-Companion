namespace Hearthpulse.Core;

public static class AppPaths
{
    /// <summary>
    /// The portable zip ships a portable.txt next to the app: all data then lives in a "data" folder beside it.
    /// Declared before <see cref="Root"/>, which reads it.
    /// </summary>
    public static bool IsPortable { get; } = File.Exists(Path.Combine(AppContext.BaseDirectory, "portable.txt"));

    /// <summary>
    /// Data folder: %APPDATA%\Hearthpulse on Windows, ~/Library/Application Support/Hearthpulse on macOS,
    /// ~/.local/share/Hearthpulse on Linux, the app's private files on Android. HEARTHPULSE_DATA overrides it.
    /// A relative HEARTHPULSE_DATA is made full: WPF art loads through a file URI, which a relative path breaks (every cached
    /// picture was taken for unreadable and deleted).
    /// </summary>
    public static string Root { get; } = Ensure(Environment.GetEnvironmentVariable("HEARTHPULSE_DATA") is { Length: > 0 } custom
        ? Path.GetFullPath(custom)
        : IsPortable ? PortableRoot()
        : Path.Combine(DefaultParent(), "Hearthpulse"));

    public static string Cache { get; } = Ensure(Path.Combine(Root, "cache"));

    public static string Images { get; } = Ensure(Path.Combine(Cache, "images"));

    public static string Settings => Path.Combine(Root, "settings.json");

    public static string Database => Path.Combine(Root, "history.db");

    public static string LogFile => Path.Combine(Root, "hearthpulse.log");

    /// <summary>One match replay file per game (<c>Replay/ReplayStore</c>); created on the first save.</summary>
    public static string Replays => Path.Combine(Root, "replays");

    /// <summary>
    /// The fights of the player's Battlegrounds games as the simulator got them, one file per game
    /// (<c>Tracking/CombatCaptureStore</c>); local only, never sent; created on the first save.
    /// </summary>
    public static string CombatCaptures => Path.Combine(Root, "combat-captures");

    /// <summary>
    /// The player's card collection as last read from the game client (<c>Collection/CollectionStore</c>,
    /// docs/collection.md); local only, never sent; created on the first read.
    /// </summary>
    public static string Collection => Path.Combine(Root, "collection.json");

    /// <summary>
    /// The player's card backs and coins as last read from the game client (<c>Collection/CosmeticsStore</c>,
    /// docs/collection-cosmetics.md); local only, never sent; created on the first read.
    /// </summary>
    public static string Cosmetics => Path.Combine(Root, "cosmetics.json");

    /// <summary>
    /// The client's achievements with the player's progress as last read (<c>Progression/AchievementsStore</c>,
    /// docs/collection-cosmetics.md); local only, never sent; created on the first read.
    /// </summary>
    public static string Achievements => Path.Combine(Root, "achievements.json");

    /// <summary>
    /// Saved and imported replays (<c>Replay/ReplayLibrary</c>, <c>docs/replay-library.md</c>): Documents\Hearthpulse\Replays,
    /// outside the data folder so that its clean-up, updates and uninstalling never touch them. With HEARTHPULSE_DATA,
    /// in a portable copy or without a Documents folder: <c>&lt;data&gt;\library</c>. Created on the first save.
    /// </summary>
    public static string LibraryRoot { get; } = LibraryInData ? Path.Combine(Root, "library") : Path.Combine(Documents, "Hearthpulse", "Replays");

    /// <summary>Replays the player starred: copies kept forever.</summary>
    public static string SavedReplays => Path.Combine(LibraryRoot, LibraryInData ? "saved" : "Saved");

    /// <summary>Replays imported from a file or a Power.log, after the import filter.</summary>
    public static string ImportedReplays => Path.Combine(LibraryRoot, LibraryInData ? "imported" : "Imported");

    private static string Documents => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    private static bool LibraryInData => Environment.GetEnvironmentVariable("HEARTHPULSE_DATA") is { Length: > 0 } || IsPortable || Documents.Length == 0;

    /// <summary>Copies made for "Share", deleted after a day.</summary>
    public static string ShareTemp => Path.Combine(Cache, "share");

    // Next to the app. A macOS app bundle is never written to (that would break its signature), so there the
    // folder sits beside Hearthpulse.app instead.
    private static string PortableRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (dir is { Name: "MacOS", Parent: { Name: "Contents", Parent: { } bundle } }
            && bundle.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && bundle.Parent is { } outside)
        {
            return Path.Combine(outside.FullName, "Hearthpulse Data");
        }

        return Path.Combine(AppContext.BaseDirectory, "data");
    }

    private static string DefaultParent()
    {
        if (OperatingSystem.IsWindows())
        {
            return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        }

        // .NET maps LocalApplicationData to ~/Library/Application Support on macOS and ~/.local/share on Linux.
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return local.Length > 0 ? local : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
    }

    private static string Ensure(string path)
    {
        Directory.CreateDirectory(path);
        return path;
    }
}

/// <summary>Tiny append-only diagnostic log.</summary>
public static class Diag
{
    private static readonly Diagnostics.DiagFile Log = new(AppPaths.LogFile);

    public static void Info(string message) => Log.Write("INFO", message);

    public static void Debug(string message) => Log.Write("DEBUG", message);

    /// <summary>
    /// Regular state reports (heartbeats), so a log shows what every part was doing when something stopped. A part at rest
    /// is written every ten minutes and right before the next other line, not each time.
    /// </summary>
    /// <param name="part">The part's name; each part has one report waiting at most.</param>
    /// <param name="active">Whether the part did something since its last report.</param>
    public static void State(string part, bool active, string message) => Log.WriteState(part, active, message);

    public static void Error(string message, Exception? ex = null) =>
        Log.Write("ERROR", ex is null ? message : $"{message}: {ex}");
}
