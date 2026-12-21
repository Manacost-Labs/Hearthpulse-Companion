using Hearthpulse.Core.Replay;

namespace Hearthpulse.Core.Replay3D;

/// <summary>What the 3D replay's server reads from: the player's page, the asset pack and the two replay shelves.</summary>
/// <param name="Player">The player's folder (<see cref="ReplayPlayerFolders.FindPlayer()"/>), asked on every request.</param>
/// <param name="Assets">The pack's folder (<see cref="ReplayPlayerFolders.FindAssets(string?)"/>): the setting can change while
/// the server runs.</param>
/// <param name="Recent">The replays of recent games (<see cref="AppPaths.Replays"/>).</param>
/// <param name="Saved">The starred replays (<see cref="AppPaths.SavedReplays"/>).</param>
/// <param name="Site">The site's pack, asked for the pack's files while <paramref name="Assets"/> names no folder; null
/// serves only a pack on disk.</param>
public sealed record ReplayPlayerSources(Func<string?> Player, Func<string?> Assets, string Recent, string Saved, ReplaySitePack? Site = null);

/// <summary>A file the server sends and how long the web view may keep it.</summary>
internal readonly record struct ReplayPlayerFile(string Path, string CacheControl);

/// <summary>
/// The server's addresses, all under <c>/&lt;token&gt;/</c> (<c>docs/replay-3d.md</c>): the page, its scripts and
/// pictures, the pack, and a replay of the Recent or Saved shelf by its file name. Nothing else on disk can be reached:
/// a path segment that is empty, starts with a dot, or has a backslash, a colon or a control character is refused before
/// the path is built, and the built path must still be inside its folder.
/// </summary>
internal static class ReplayPlayerRoutes
{
    /// <summary>The page's address prefix of each replay shelf the player may open.</summary>
    public const string RecentPrefix = "replays";

    public const string SavedPrefix = "saved";

    private const string NoCache = "no-cache";

    /// <summary>The player's scripts and styles have the build's hash in their names: a new build is a new name.</summary>
    private const string Immutable = "max-age=31536000, immutable";

    private const string Day = "max-age=86400";

    /// <summary>The file at a request's path (without the query), or null for 404.</summary>
    public static ReplayPlayerFile? Resolve(string path, string token, ReplayPlayerSources sources)
    {
        var prefix = "/" + token + "/";
        if (!path.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = path[prefix.Length..];
        if (rest.Length == 0)
        {
            return Under(sources.Player(), [ReplayPlayerFolders.PlayerPage], NoCache);
        }

        if (Segments(rest) is not { } parts)
        {
            return null;
        }

        return parts[0] switch
        {
            ReplayPlayerFolders.PlayerPage when parts.Length == 1 => Under(sources.Player(), parts, NoCache),
            "assets" when parts.Length > 1 => Under(sources.Player(), parts, Immutable),
            "ui" when parts.Length > 1 => Under(sources.Player(), parts, Day),
            ReplayPlayerFolders.DataPackFolder when parts.Length > 1 => Under(sources.Assets(), parts[1..], PackCache(parts[1..])),
            RecentPrefix when IsReplay(parts) => Under(sources.Recent, parts[1..], NoCache),
            SavedPrefix when IsReplay(parts) => Under(sources.Saved, parts[1..], NoCache),
            _ => null,
        };
    }

    /// <summary>
    /// The path's segments under <c>replay-assets/</c> (checked as <see cref="Resolve"/> checks them), or null for any
    /// other address: what the server asks the site's pack for when no pack is on disk.
    /// </summary>
    public static string[]? PackParts(string path, string token)
    {
        var prefix = "/" + token + "/";
        return path.StartsWith(prefix, StringComparison.Ordinal)
               && Segments(path[prefix.Length..]) is [ReplayPlayerFolders.DataPackFolder, _, ..] parts
            ? parts[1..]
            : null;
    }

    /// <summary>current.json names the build and is asked again each time; a build's files never change.</summary>
    public static string PackCache(string[] parts) => parts is [ReplayPlayerFolders.PackIndex] ? NoCache : Day;

    /// <summary>The shelf's prefix in the page's address, or null for a shelf the server does not serve.</summary>
    public static string? PrefixOf(ReplayShelf shelf) => shelf switch
    {
        ReplayShelf.Recent => RecentPrefix,
        ReplayShelf.Saved => SavedPrefix,
        _ => null,
    };

    /// <summary>A replay file name the server would serve: one plain segment ending in <c>.hpr</c>.</summary>
    public static bool IsReplayName(string name) =>
        IsPlainSegment(name) && name.EndsWith(".hpr", StringComparison.OrdinalIgnoreCase);

    private static bool IsReplay(string[] parts) => parts.Length == 2 && IsReplayName(parts[1]);

    /// <summary>The path's decoded segments, or null when one of them could step outside its folder.</summary>
    private static string[]? Segments(string rest)
    {
        var parts = rest.Split('/');
        for (var i = 0; i < parts.Length; i++)
        {
            string decoded;
            try
            {
                decoded = Uri.UnescapeDataString(parts[i]);
            }
            catch (UriFormatException)
            {
                return null;
            }

            // An encoded slash decodes into one: checked after decoding, so %2e%2e and %2F are refused too.
            if (!IsPlainSegment(decoded))
            {
                return null;
            }

            parts[i] = decoded;
        }

        return parts;
    }

    /// <summary>
    /// Not empty, no leading dot (<c>.</c>, <c>..</c>, the pack's <c>.cache</c> and <c>.staging</c> folders), no separator,
    /// no drive or stream colon, no control character, no trailing dot or space (Windows drops them, so two names would
    /// reach one file).
    /// </summary>
    internal static bool IsPlainSegment(string segment) =>
        segment.Length > 0
        && segment[0] != '.'
        && segment[^1] != '.'
        && segment[^1] != ' '
        && !segment.Any(c => c is '/' or '\\' or ':' || char.IsControl(c));

    private static ReplayPlayerFile? Under(string? root, string[] parts, string cache)
    {
        if (root is not { Length: > 0 })
        {
            return null;
        }

        var folder = Path.GetFullPath(root);
        var full = Path.GetFullPath(Path.Join([folder, .. parts]));
        var inside = folder.EndsWith(Path.DirectorySeparatorChar) ? folder : folder + Path.DirectorySeparatorChar;
        return full.StartsWith(inside, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
            ? new ReplayPlayerFile(full, cache)
            : null;
    }
}
