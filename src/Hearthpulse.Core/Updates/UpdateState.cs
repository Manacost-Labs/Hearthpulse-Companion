using System.Text.Json;

namespace Hearthpulse.Core.Updates;

/// <summary>
/// Where the updater keeps its small state, the clock it goes by and the keys it trusts: one value so tests pass a temp
/// folder, a fixed clock and their own keys. The folder is &lt;data&gt;/update-state, not &lt;data&gt;/updates (a full
/// download clears every other file there).
/// </summary>
internal sealed record UpdateContext(string StateDirectory, Func<DateTimeOffset> Now, IReadOnlyList<byte[]> Keys)
{
    /// <summary>The fallback feed asked when the GitHub API cannot be (<see cref="UpdateManifest"/>); tests pass their own.</summary>
    public ReleaseFeed Feed { get; init; } = ReleaseFeed.GitHub;
    public Func<PreviewChannel> Preview { get; init; } = static () => PreviewChannel.Stable;

    public static UpdateContext Default() =>
        new(Path.Combine(AppPaths.Root, "update-state"), () => DateTimeOffset.UtcNow, UpdateSignature.EmbeddedKeys);
}

/// <summary>
/// The addresses of the fallback feed: the newest release's file by name (GitHub's releases/latest/download redirect,
/// which does not go through the API and its limit) and a file of a given release by tag.
/// </summary>
internal sealed record ReleaseFeed(Func<string, string> Latest, Func<string, string, string> Tagged)
{
    private const string Base = "https://github.com/" + UpdateService.RepoOwner + "/" + UpdateService.RepoName + "/releases/";

    public static ReleaseFeed GitHub { get; } = new(name => Base + "latest/download/" + name, (tag, name) => Base + "download/" + tag + "/" + name);
}

/// <summary>
/// The last finished check (update-state/last-check.txt, an ISO 8601 moment), so Settings → About says when the app
/// last asked, across restarts. Best effort: an unreadable file is "never".
/// </summary>
internal static class LastCheck
{
    public const string FileName = "last-check.txt";

    public static DateTimeOffset? Read(string stateDirectory)
    {
        try
        {
            var path = Path.Combine(stateDirectory, FileName);
            return File.Exists(path)
                   && DateTimeOffset.TryParse(File.ReadAllText(path).Trim(), System.Globalization.CultureInfo.InvariantCulture,
                       System.Globalization.DateTimeStyles.RoundtripKind, out var at)
                ? at
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Info($"Update state: {FileName} could not be read ({ex.Message}).");
            return null;
        }
    }

    public static void Write(string stateDirectory, DateTimeOffset at)
    {
        try
        {
            Directory.CreateDirectory(stateDirectory);
            File.WriteAllText(Path.Combine(stateDirectory, FileName), at.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Info($"Update state: {FileName} could not be saved ({ex.Message}).");
        }
    }
}

/// <summary>
/// The last 200 answer of releases/latest with its ETag (update-state/latest-release.json), so the next check can ask
/// "changed since?" and a 304 reads the release from here. A file that cannot be read is deleted, and the check then
/// asks without If-None-Match.
/// </summary>
internal static class ReleaseCache
{
    public const string FileName = "latest-release.json";

    public sealed record Entry(string ETag, string Body);

    public static Entry? Read(string stateDirectory)
    {
        var path = Path.Combine(stateDirectory, FileName);
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("etag", out var etag) && etag.ValueKind == JsonValueKind.String && etag.GetString() is { Length: > 0 } tag
                && doc.RootElement.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String && body.GetString() is { Length: > 0 } text)
            {
                return new Entry(tag, text);
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Diag.Info($"Update check: the saved release answer could not be read ({ex.Message}); asking afresh.");
        }

        TryDelete(path);
        return null;
    }

    /// <summary>Keeps the answer with its ETag; an answer without an ETag cannot be asked about again, so nothing is kept.</summary>
    public static void Write(string stateDirectory, string? etag, string body)
    {
        var path = Path.Combine(stateDirectory, FileName);
        if (string.IsNullOrEmpty(etag))
        {
            TryDelete(path);
            return;
        }

        try
        {
            Directory.CreateDirectory(stateDirectory);
            var temp = path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new Dictionary<string, string> { ["etag"] = etag, ["body"] = body }));
            File.Move(temp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Info($"Update check: the release answer could not be saved ({ex.Message}).");
        }
    }

    internal static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Info($"Update state: {Path.GetFileName(path)} could not be deleted ({ex.Message}).");
        }
    }
}
