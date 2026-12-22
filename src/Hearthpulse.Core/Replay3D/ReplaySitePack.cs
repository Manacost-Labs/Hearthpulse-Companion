using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Hearthpulse.Core.Replay3D;

/// <summary>
/// The asset pack on hearthpulse.net (<c>docs/replay-3d.md</c>): what the 3D board draws with when no pack of the
/// player's own is set. The player's page reads its pack only from its own host, so the app's local server asks the
/// site for each file the page wants and keeps it in a disk cache (<c>&lt;data&gt;\replay-cache</c>) of bounded size,
/// the least recently used files out first. Only <c>https://hearthpulse.net</c> is asked (a redirect elsewhere is
/// refused), and a file the build's manifest lists with a SHA-256 is kept only when it matches.
/// </summary>
public sealed partial class ReplaySitePack
{
    /// <summary>The pack's folder on the site; nothing else is ever asked.</summary>
    public static readonly Uri Base = new("https://hearthpulse.net/replay-assets/");

    /// <summary>The cache's folder under the data folder.</summary>
    public const string CacheFolder = "replay-cache";

    /// <summary>The cache's size limit: a game's board and cards are a few hundred MB of the whole pack.</summary>
    public const long DefaultLimit = 1024L * 1024 * 1024;

    /// <summary>The largest single file taken (the pack's largest model is well under this).</summary>
    internal const long MaxFile = 64L * 1024 * 1024;

    private const int MaxIndex = 4 * 1024;
    private const long MaxManifest = 16L * 1024 * 1024;
    private const string Manifest = "manifest.json";
    private const string Temp = ".tmp";

    /// <summary>The build the site named is trusted this long before current.json is asked again.</summary>
    private static readonly TimeSpan Fresh = TimeSpan.FromMinutes(5);

    /// <summary>After a failed ask, the site is not asked again this soon unless "Retry" asks for it.</summary>
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan IndexTimeout = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan FileTimeout = TimeSpan.FromSeconds(90);

    private readonly HttpClient _http;
    private readonly string _root;
    private readonly long _limit;
    private readonly Func<DateTime> _now;
    private readonly Lock _gate = new();
    private readonly Lock _trimGate = new();
    private readonly ConcurrentDictionary<string, Task<string?>> _loading = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, string>> _hashes = new(StringComparer.Ordinal);
    private string? _build;
    private DateTime _buildAt;
    private DateTime _failedAt = DateTime.MinValue;
    private long _size = -1;
    private SiteAnswer _told = SiteAnswer.Build;
    private volatile bool _notPublished;

    /// <summary>What the site said to the last ask for current.json.</summary>
    private enum SiteAnswer
    {
        Build,
        NotPublished,
        Unreachable,
    }

    public ReplaySitePack(HttpClient http, string root, long limit = DefaultLimit, Func<DateTime>? utcNow = null)
    {
        _http = http;
        _root = Path.GetFullPath(root);
        _limit = limit;
        _now = utcNow ?? (() => DateTime.UtcNow);
    }

    /// <summary>The app's: <c>&lt;data&gt;\replay-cache</c>, the app's one HTTP client.</summary>
    public static ReplaySitePack ForApp(HttpClient http) => new(http, Path.Combine(AppPaths.Root, CacheFolder));

    /// <summary>The cache's folder.</summary>
    public string Root => _root;

    private string IndexPath => Path.Combine(_root, ReplayPlayerFolders.PackIndex);

    /// <summary>
    /// Whether the site's pack answers: its current.json names a build. A known build is trusted for a few minutes and a
    /// failure is not asked again for half a minute, unless <paramref name="fresh"/> (the "Retry" button).
    /// </summary>
    public async Task<bool> IsReachableAsync(bool fresh, CancellationToken cancel = default) =>
        await BuildAsync(fresh, cancel).ConfigureAwait(false) is not null;

    /// <summary>
    /// The site answered its last ask that it has no pack (current.json: 404 or 410): the pack is not published yet, so
    /// the board is said to come later rather than the connection to be checked.
    /// </summary>
    public bool NotPublished => _notPublished;

    /// <summary>
    /// The cached file for a path under <c>replay-assets/</c> (its segments already checked by the server's routes),
    /// asked from the site on a miss; null when the site does not have it or cannot be reached.
    /// </summary>
    public async Task<string?> FileAsync(IReadOnlyList<string> parts, CancellationToken cancel)
    {
        if (parts is [ReplayPlayerFolders.PackIndex])
        {
            return await BuildAsync(fresh: false, cancel).ConfigureAwait(false) is null ? null : IndexPath;
        }

        if (parts.Count < 2 || !IsBuild(parts[0]) || parts.Any(p => p.StartsWith('.')))
        {
            return null;
        }

        var path = Path.GetFullPath(Path.Combine([_root, .. parts]));
        if (!path.StartsWith(_root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (File.Exists(path))
        {
            Touch(path);
            return path;
        }

        var relative = string.Join('/', parts);
        var task = _loading.GetOrAdd(
            relative,
            static (_, ask) => ask.Pack.DownloadAsync(ask.Parts, ask.Path),
            (Pack: this, Parts: parts.ToArray(), Path: path));
        try
        {
            return await task.WaitAsync(cancel).ConfigureAwait(false);
        }
        finally
        {
            if (task.IsCompleted)
            {
                _loading.TryRemove(KeyValuePair.Create(relative, task));
            }
        }
    }

    /// <summary>
    /// The build the site names now (current.json is cached as it was read); while the site cannot be reached, the build
    /// downloaded ahead (<see cref="PreloadAsync"/>), whose board opens without the network; else null.
    /// </summary>
    internal async Task<string?> BuildAsync(bool fresh, CancellationToken cancel) =>
        await SiteBuildAsync(fresh, cancel).ConfigureAwait(false) ?? Preloaded();

    /// <summary>The build the site names now, or null when it cannot be reached.</summary>
    private async Task<string?> SiteBuildAsync(bool fresh, CancellationToken cancel)
    {
        var now = _now();
        lock (_gate)
        {
            if (_build is { } known && now - _buildAt < Fresh)
            {
                return known;
            }

            if (!fresh && now - _failedAt < Quiet)
            {
                return null;
            }
        }

        var answer = await GetSmallAsync(new Uri(Base, ReplayPlayerFolders.PackIndex), MaxIndex, IndexTimeout, cancel).ConfigureAwait(false);
        var build = answer.Body is null ? null : BuildOf(answer.Body);
        if (build is not null && !WriteIndex(build))
        {
            build = null;
        }

        // The site answers that it has no pack (404, 410): not published yet. Anything else is "cannot be reached".
        var notPublished = build is null && answer.Status is HttpStatusCode.NotFound or HttpStatusCode.Gone;
        bool same;
        lock (_gate)
        {
            if (build is null)
            {
                _build = null;
                _failedAt = now;
            }
            else
            {
                _build = build;
                _buildAt = now;
            }

            var kind = build is not null ? SiteAnswer.Build : notPublished ? SiteAnswer.NotPublished : SiteAnswer.Unreachable;
            same = kind == _told;
            _told = kind;
            _notPublished = notPublished;
        }

        // Said once when the answer changes, not on every ask: an app run before the site has its pack logs one line.
        if (!same && build is null)
        {
            Diag.Info(notPublished
                ? "3D replay: the site has no asset pack yet (current.json: 404); the table stands in for the board"
                : "3D replay: the site's asset pack cannot be reached");
        }

        return build;
    }

    /// <summary>The build current.json names: a folder name like <c>37.2.2.260747-847d2684</c>, else null.</summary>
    internal static string? BuildOf(byte[] json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                   && doc.RootElement.TryGetProperty("build", out var build) && build.ValueKind == JsonValueKind.String
                   && build.GetString() is { } name && IsBuild(name)
                ? name
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// The pack's build names (the player's <c>docs/player.md</c>, "Preload"): a letter or digit, then up to 63 letters,
    /// digits, dots, underscores and hyphens; not ending in a dot (Windows drops it, so two names would reach one folder).
    /// </summary>
    internal static bool IsBuild(string name) => BuildName().IsMatch(name) && !name.EndsWith('.');

    [GeneratedRegex(@"^[0-9A-Za-z][0-9A-Za-z._-]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex BuildName();

    /// <summary>Only the site itself, over HTTPS on its own port: a redirect anywhere else is not followed into the cache.</summary>
    internal static bool IsSite(Uri? uri) =>
        uri is { Scheme: "https", IsDefaultPort: true } && string.Equals(uri.Host, Base.Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>current.json as the page reads it, written over the last one in one move.</summary>
    private bool WriteIndex(string build)
    {
        try
        {
            Directory.CreateDirectory(_root);
            var temp = TempPath();
            File.WriteAllText(temp, "{\"build\": \"" + build + "\"}");
            File.Move(temp, IndexPath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("3D replay: could not write the site pack's current.json", ex);
            return false;
        }
    }

    /// <summary>A small file's body (null when it could not be had) and the site's status code (null without the site's answer).</summary>
    private readonly record struct SmallFile(byte[]? Body, HttpStatusCode? Status);

    private async Task<SmallFile> GetSmallAsync(Uri uri, int max, TimeSpan timeout, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);
        try
        {
            using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            if (!IsSite(response.RequestMessage?.RequestUri))
            {
                return default;
            }

            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > max)
            {
                return new SmallFile(null, response.StatusCode);
            }

            var stream = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                using var body = new MemoryStream();
                var buffer = new byte[4096];
                int read;
                while ((read = await stream.ReadAsync(buffer, limit.Token).ConfigureAwait(false)) > 0)
                {
                    if (body.Length + read > max)
                    {
                        return new SmallFile(null, response.StatusCode);
                    }

                    await body.WriteAsync(buffer.AsMemory(0, read), limit.Token).ConfigureAwait(false);
                }

                return new SmallFile(body.ToArray(), response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            cancel.ThrowIfCancellationRequested();
            return default;
        }
    }

    /// <summary>One file from the site into the cache: checked against the manifest's SHA-256 when it lists one.</summary>
    private async Task<string?> DownloadAsync(string[] parts, string path)
    {
        string? expected = null;
        if (parts is not [_, Manifest])
        {
            if (await HashesAsync(parts[0]).ConfigureAwait(false) is not { } hashes)
            {
                return null;
            }

            hashes.TryGetValue(string.Join('/', parts.Skip(1)), out expected);
        }

        var length = await SaveAsync(parts, path, expected, -1, CancellationToken.None).ConfigureAwait(false);
        if (length < 0)
        {
            return null;
        }

        Added(length);
        return path;
    }

    /// <summary>
    /// A file of the site's pack (<paramref name="parts"/> under <c>replay-assets/</c>) written to a temporary name, checked
    /// against <paramref name="sha256"/> and <paramref name="size"/> when given (-1: any size up to <see cref="MaxFile"/>),
    /// then moved to <paramref name="path"/>. Its length, or -1 when it could not be had or does not match.
    /// </summary>
    private async Task<long> SaveAsync(string[] parts, string path, string? sha256, long size, CancellationToken cancel)
    {
        var name = string.Join('/', parts);
        var uri = new Uri(Base, string.Join('/', parts.Select(Uri.EscapeDataString)));
        var temp = TempPath();
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            limit.CancelAfter(FileTimeout);
            using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            var most = size >= 0 ? size : MaxFile;
            if (!response.IsSuccessStatusCode || !IsSite(response.RequestMessage?.RequestUri) || response.Content.Headers.ContentLength > most)
            {
                return -1;
            }

            long length = 0;
            byte[] hash;
            var source = await response.Content.ReadAsStreamAsync(limit.Token).ConfigureAwait(false);
            await using (source.ConfigureAwait(false))
            {
                var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                await using (target.ConfigureAwait(false))
                {
                    using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                    var buffer = new byte[81920];
                    int read;
                    while ((read = await source.ReadAsync(buffer, limit.Token).ConfigureAwait(false)) > 0)
                    {
                        length += read;
                        if (length > most)
                        {
                            return -1;
                        }

                        sha.AppendData(buffer, 0, read);
                        await target.WriteAsync(buffer.AsMemory(0, read), limit.Token).ConfigureAwait(false);
                    }

                    hash = sha.GetHashAndReset();
                }
            }

            if ((sha256 is not null && !string.Equals(Convert.ToHexStringLower(hash), sha256, StringComparison.OrdinalIgnoreCase))
                || (size >= 0 && length != size))
            {
                Diag.Info($"3D replay: {name} from the site does not match the pack's list; not kept");
                return -1;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Move(temp, path, overwrite: true);
            return length;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            cancel.ThrowIfCancellationRequested();
            Diag.Info($"3D replay: {name} could not be fetched from the site ({ex.GetType().Name})");
            return -1;
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>The manifest's SHA-256 of each file it lists (path under the build folder), or null when it cannot be had.</summary>
    private async Task<IReadOnlyDictionary<string, string>?> HashesAsync(string build)
    {
        if (_hashes.TryGetValue(build, out var known))
        {
            return known;
        }

        if (await FileAsync([build, Manifest], CancellationToken.None).ConfigureAwait(false) is not { } manifest)
        {
            return null;
        }

        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            if (new FileInfo(manifest).Length > MaxManifest)
            {
                throw new InvalidDataException("manifest too large");
            }

            using var doc = JsonDocument.Parse(await File.ReadAllBytesAsync(manifest).ConfigureAwait(false));
            Collect(doc.RootElement, hashes);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Diag.Info($"3D replay: the site pack's manifest of {build} is unreadable; it is fetched again");
            TryDelete(manifest);
            return null;
        }

        return _hashes.GetOrAdd(build, hashes);
    }

    /// <summary>Every object of the manifest with a <c>file</c> and a 64-digit <c>sha256</c>.</summary>
    internal static void Collect(JsonElement element, Dictionary<string, string> hashes)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                Collect(item, hashes);
            }

            return;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        if (element.TryGetProperty("file", out var file) && file.ValueKind == JsonValueKind.String
            && element.TryGetProperty("sha256", out var sha) && sha.ValueKind == JsonValueKind.String
            && file.GetString() is { Length: > 0 } name && sha.GetString() is { Length: 64 } digest)
        {
            hashes[name] = digest;
        }

        foreach (var property in element.EnumerateObject())
        {
            Collect(property.Value, hashes);
        }
    }

    private string TempPath()
    {
        var folder = Path.Combine(_root, Temp);
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, Guid.NewGuid().ToString("N"));
    }

    private void Touch(string path)
    {
        try
        {
            // One stamp per match watched is enough to tell what is used: a page asks for hundreds of files, again and again.
            if (_now() - File.GetLastAccessTimeUtc(path) > TimeSpan.FromMinutes(30))
            {
                File.SetLastAccessTimeUtc(path, _now());
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Read-only or in use: it only goes out of the cache a little sooner.
        }
    }

    private void Added(long bytes)
    {
        bool over;
        lock (_gate)
        {
            _size = _size < 0 ? -1 : _size + bytes;
            over = _size < 0 || _size > _limit;
        }

        if (over)
        {
            Trim();
        }
    }

    /// <summary>
    /// Measures the cache and, past its limit, deletes the least recently used files down to four fifths of it (a page
    /// still reading one keeps it: the server opens files for sharing with delete). Temporary files of a download that
    /// never finished go after an hour; the build downloaded ahead and its marker stay.
    /// </summary>
    internal void Trim()
    {
        lock (_trimGate)
        {
            var files = new List<FileInfo>();
            try
            {
                if (Directory.Exists(_root))
                {
                    files.AddRange(new DirectoryInfo(_root).EnumerateFiles("*", SearchOption.AllDirectories));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return;
            }

            var temp = Path.Combine(_root, Temp) + Path.DirectorySeparatorChar;
            var total = 0L;
            var kept = new List<FileInfo>();
            foreach (var file in files)
            {
                if (file.FullName.StartsWith(temp, StringComparison.OrdinalIgnoreCase))
                {
                    if (_now() - file.LastWriteTimeUtc > CacheCleanup.OrphanAge)
                    {
                        TryDelete(file.FullName);
                    }

                    continue;
                }

                total += file.Length;
                if (!IsPackIndex(file.FullName) && !IsPinned(file.FullName))
                {
                    kept.Add(file);
                }
            }

            if (total > _limit)
            {
                var target = _limit / 5 * 4;
                foreach (var file in kept.OrderBy(f => f.LastAccessTimeUtc))
                {
                    if (total <= target)
                    {
                        break;
                    }

                    var length = file.Length;
                    if (TryDelete(file.FullName))
                    {
                        total -= length;
                    }
                }
            }

            lock (_gate)
            {
                _size = total;
            }
        }
    }

    /// <summary>
    /// A file the pack is read by, which the limit never takes: current.json, and a build's manifest.json and files.json
    /// (without its manifest every other file of the build is refused until it is fetched again).
    /// </summary>
    private bool IsPackIndex(string fullPath)
    {
        if (string.Equals(fullPath, IndexPath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var name = Path.GetFileName(fullPath);
        return (string.Equals(name, Manifest, StringComparison.OrdinalIgnoreCase) || string.Equals(name, FileList, StringComparison.OrdinalIgnoreCase))
               && Path.GetDirectoryName(Path.GetDirectoryName(fullPath)) is { } parent
               && string.Equals(parent, _root, StringComparison.OrdinalIgnoreCase)
               && IsBuild(Path.GetFileName(Path.GetDirectoryName(fullPath)!));
    }

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
