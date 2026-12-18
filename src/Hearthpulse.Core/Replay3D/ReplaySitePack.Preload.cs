using System.Security.Cryptography;
using System.Text.Json;

namespace Hearthpulse.Core.Replay3D;

/// <summary>Where the download of the site's pack ahead stands (Settings, "Data").</summary>
public enum ReplayPackState
{
    NotDownloaded,
    Downloading,
    Paused,
    Ready,
    Failed,

    /// <summary>The site has no pack yet (current.json: 404): the download waits for it, quietly.</summary>
    Unavailable,
}

/// <summary>The download ahead: its state, the bytes of the board's files checked so far of all of them, its build.</summary>
public readonly record struct ReplayPackStatus(ReplayPackState State, long Done, long Total, string? Build)
{
    /// <summary>How much of the board's files is checked, 0 to 100.</summary>
    public int Percent => Total <= 0 ? 0 : (int)Math.Clamp(Done * 100 / Total, 0, 100);
}

/// <summary>One file of the pack's <c>files.json</c>: its path under the build folder, size, SHA-256, and whether the board needs it to open.</summary>
public sealed record ReplayPackFile(string Path, long Size, string Sha256, bool Core);

/// <summary>A build's <c>files.json</c> as checked: every path plain, every size and hash well formed.</summary>
public sealed record ReplayPackFileList(string Build, string ManifestSha256, IReadOnlyList<ReplayPackFile> Files);

/// <summary>
/// The download ahead (the player's <c>docs/player.md</c>, "Preload: files.json"): the files the board needs to open
/// (group <c>core</c>, about 75 MB) of the build the site names, each checked against <c>files.json</c> and written under
/// a temporary name first, then <c>manifest.json</c> against its hash, then the marker (<c>.preload.json</c>) last: the
/// switch to the new build, after which the old one goes. Card art stays on demand. A replay then opens without waiting
/// and, with the site out of reach, without the network; the files downloaded ahead never leave the cache by its limit.
/// </summary>
public sealed partial class ReplaySitePack
{
    private const string Marker = ".preload.json";
    private const string FileList = "files.json";
    private const int MaxFileList = 32 * 1024 * 1024;
    private const int MaxPath = 400;
    private static readonly TimeSpan FileListTimeout = TimeSpan.FromSeconds(60);

    private readonly Lock _preloadGate = new();
    private Task<bool>? _preloading;
    private CancellationTokenSource? _preloadCancel;
    private HashSet<string>? _pinned;
    private ReplayPackStatus? _status;

    /// <summary>The download ahead's state changed (raised on a worker thread).</summary>
    public event Action<ReplayPackStatus>? StatusChanged;

    /// <summary>How long a paused download waits before it looks again (shorter in tests).</summary>
    internal TimeSpan PauseCheck { get; init; } = TimeSpan.FromSeconds(3);

    private string MarkerPath => Path.Combine(_root, Marker);

    /// <summary>Where the download ahead stands: ready when a build's board files are all on disk.</summary>
    public ReplayPackStatus Status
    {
        get
        {
            lock (_preloadGate)
            {
                if (_status is { } known)
                {
                    return known;
                }
            }

            var marker = ReadMarker();
            var status = marker is null
                ? new ReplayPackStatus(ReplayPackState.NotDownloaded, 0, 0, null)
                : new ReplayPackStatus(ReplayPackState.Ready, 1, 1, marker.Value.Build);
            lock (_preloadGate)
            {
                _status ??= status;
                return _status.Value;
            }
        }
    }

    /// <summary>
    /// Downloads the board's files of the build the site names, once per build; while <paramref name="paused"/> says so
    /// (Hearthstone is in a game) it waits between files. One download at a time: a second call joins the running one.
    /// True when the build is ready.
    /// </summary>
    public Task<bool> PreloadAsync(Func<bool> paused, CancellationToken cancel = default)
    {
        lock (_preloadGate)
        {
            if (_preloading is { IsCompleted: false } running)
            {
                return running;
            }

            var source = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            _preloadCancel = source;
            _preloading = Task.Run(async () =>
            {
                try
                {
                    return await RunPreloadAsync(paused, source.Token).ConfigureAwait(false);
                }
                finally
                {
                    lock (_preloadGate)
                    {
                        if (ReferenceEquals(_preloadCancel, source))
                        {
                            _preloadCancel = null;
                        }
                    }

                    source.Dispose();
                }
            }, CancellationToken.None);
            return _preloading;
        }
    }

    /// <summary>
    /// Deletes the cached pack (every build, the marker and current.json) after stopping a download ahead, so that the
    /// page fetches it again ("Download again" of a broken pack).
    /// </summary>
    public async Task ForgetAsync()
    {
        Task<bool>? running;
        lock (_preloadGate)
        {
            _preloadCancel?.Cancel();
            running = _preloading;
        }

        if (running is not null)
        {
            try
            {
                await running.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Stopped for this.
            }
        }

        lock (_gate)
        {
            _build = null;
            _failedAt = DateTime.MinValue;
            _size = -1;
        }

        _hashes.Clear();
        TryDelete(MarkerPath);
        TryDelete(IndexPath);
        RemoveBuilds(keep: null);
        lock (_preloadGate)
        {
            _pinned = [];
        }

        Report(new ReplayPackStatus(ReplayPackState.NotDownloaded, 0, 0, null));
    }

    /// <summary>The cache's size on disk, in bytes (Settings shows it).</summary>
    public long DiskBytes()
    {
        try
        {
            return Directory.Exists(_root)
                ? new DirectoryInfo(_root).EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length)
                : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <summary>
    /// A build's <c>files.json</c>, or null when any part of it is not as the player's contract says: schema 1, its own
    /// build, a 64-digit manifest hash, and each file a plain relative path (no <c>..</c>, no backslash, no leading dot),
    /// a size up to <see cref="MaxFile"/> and a 64-digit SHA-256. One bad entry refuses the whole list.
    /// </summary>
    internal static ReplayPackFileList? FileListOf(byte[] json, string build)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.Number
                || !schema.TryGetInt32(out var version) || version != 1
                || Text(root, "build") != build
                || Text(root, "manifestSha256") is not { } manifest || !IsSha(manifest)
                || !root.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var list = new List<ReplayPackFile>(files.GetArrayLength());
            foreach (var file in files.EnumerateArray())
            {
                if (file.ValueKind != JsonValueKind.Object
                    || Text(file, "path") is not { } path || !IsPackPath(path)
                    || Text(file, "sha256") is not { } sha || !IsSha(sha)
                    || !file.TryGetProperty("size", out var sizeValue) || sizeValue.ValueKind != JsonValueKind.Number
                    || !sizeValue.TryGetInt64(out var size) || size is < 0 or > MaxFile)
                {
                    return null;
                }

                list.Add(new ReplayPackFile(path, size, sha.ToLowerInvariant(), Text(file, "group") == "core"));
            }

            return new ReplayPackFileList(build, manifest.ToLowerInvariant(), list);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A path under the build folder as <c>files.json</c> may name one: <c>/</c>-separated plain segments.</summary>
    internal static bool IsPackPath(string path) =>
        path.Length is > 0 and <= MaxPath && path.Split('/').All(ReplayPlayerRoutes.IsPlainSegment);

    private static bool IsSha(string text) => text.Length == 64 && text.All(char.IsAsciiHexDigit);

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>The build downloaded ahead when its folder is there (current.json is written for it), else null.</summary>
    private string? Preloaded()
    {
        if (ReadMarker() is not { } marker || !Directory.Exists(Path.Combine(_root, marker.Build)))
        {
            return null;
        }

        return WriteIndex(marker.Build) ? marker.Build : null;
    }

    private async Task<bool> RunPreloadAsync(Func<bool> paused, CancellationToken cancel)
    {
        var build = await SiteBuildAsync(fresh: true, cancel).ConfigureAwait(false);
        if (build is null)
        {
            if (_notPublished)
            {
                // Not an error: the site has not published its pack yet (the site said so in the log once).
                Report(new ReplayPackStatus(ReplayPackState.Unavailable, 0, 0, null));
                return false;
            }

            return Fail(null, "the site's pack cannot be reached");
        }

        if (ReadMarker() is { } marker && marker.Build == build && Directory.Exists(Path.Combine(_root, build)))
        {
            Report(new ReplayPackStatus(ReplayPackState.Ready, 1, 1, build));
            return true;
        }

        var body = (await GetSmallAsync(new Uri(Base, Uri.EscapeDataString(build) + "/" + FileList), MaxFileList, FileListTimeout, cancel)
            .ConfigureAwait(false)).Body;
        if (body is null || FileListOf(body, build) is not { } list)
        {
            return Fail(build, "its files.json is missing or not as the player's contract says");
        }

        var core = list.Files.Where(f => f.Core).ToList();
        var total = core.Sum(f => f.Size);
        var done = 0L;
        var folder = Path.Combine(_root, build) + Path.DirectorySeparatorChar;
        Report(new ReplayPackStatus(ReplayPackState.Downloading, 0, total, build));
        foreach (var file in core)
        {
            while (paused())
            {
                Report(new ReplayPackStatus(ReplayPackState.Paused, done, total, build));
                await Task.Delay(PauseCheck, cancel).ConfigureAwait(false);
            }

            var path = Path.GetFullPath(Path.Combine(folder, file.Path));
            if (!path.StartsWith(folder, StringComparison.OrdinalIgnoreCase))
            {
                return Fail(build, $"{file.Path} is outside the build");
            }

            if (!await HasAsync(path, file.Size, file.Sha256, cancel).ConfigureAwait(false)
                && await SaveAsync([build, .. file.Path.Split('/')], path, file.Sha256, file.Size, cancel).ConfigureAwait(false) < 0)
            {
                return Fail(build, $"{file.Path} could not be downloaded");
            }

            done += file.Size;
            Report(new ReplayPackStatus(ReplayPackState.Downloading, done, total, build));
        }

        var manifest = Path.Combine(_root, build, Manifest);
        if (!await HasAsync(manifest, -1, list.ManifestSha256, cancel).ConfigureAwait(false)
            && await SaveAsync([build, Manifest], manifest, list.ManifestSha256, -1, cancel).ConfigureAwait(false) < 0)
        {
            return Fail(build, "its manifest.json does not match files.json");
        }

        cancel.ThrowIfCancellationRequested();
        if (!WriteMarker(build, list.ManifestSha256, core.Select(f => f.Path)) || !WriteIndex(build))
        {
            return Fail(build, "its marker could not be written");
        }

        // The switch is made: the builds before it go, and the cache is measured again with them gone.
        foreach (var other in _hashes.Keys.Where(b => b != build))
        {
            _hashes.TryRemove(other, out _);
        }

        RemoveBuilds(keep: build);
        lock (_gate)
        {
            _size = -1;
        }

        Diag.Info($"3D replay: the board's files of {build} are downloaded ahead ({core.Count} files)");
        Report(new ReplayPackStatus(ReplayPackState.Ready, total, total, build));
        return true;
    }

    private bool Fail(string? build, string why)
    {
        Diag.Info($"3D replay: the pack was not downloaded ahead: {why}");
        Report(new ReplayPackStatus(ReplayPackState.Failed, 0, 0, build));
        return false;
    }

    private void Report(ReplayPackStatus status)
    {
        lock (_preloadGate)
        {
            if (_status == status)
            {
                return;
            }

            _status = status;
        }

        StatusChanged?.Invoke(status);
    }

    /// <summary>Whether the file is there with this size (-1: any) and SHA-256.</summary>
    private static async Task<bool> HasAsync(string path, long size, string sha256, CancellationToken cancel)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || (size >= 0 && info.Length != size) || info.Length > MaxFile)
            {
                return false;
            }

            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true);
            await using (stream.ConfigureAwait(false))
            {
                var hash = await SHA256.HashDataAsync(stream, cancel).ConfigureAwait(false);
                return string.Equals(Convert.ToHexStringLower(hash), sha256, StringComparison.OrdinalIgnoreCase);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Whether the cache keeps this file whatever its limit: one of the board's files downloaded ahead, or their marker.</summary>
    private bool IsPinned(string fullPath)
    {
        if (string.Equals(fullPath, MarkerPath, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        HashSet<string>? pinned;
        lock (_preloadGate)
        {
            pinned = _pinned;
        }

        if (pinned is null)
        {
            pinned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (ReadMarker() is { } marker)
            {
                foreach (var path in marker.Core)
                {
                    pinned.Add(Path.GetFullPath(Path.Combine(_root, marker.Build, path)));
                }
            }

            lock (_preloadGate)
            {
                _pinned ??= pinned;
                pinned = _pinned;
            }
        }

        return pinned.Contains(fullPath);
    }

    private (string Build, string ManifestSha256, IReadOnlyList<string> Core)? ReadMarker()
    {
        try
        {
            var info = new FileInfo(MarkerPath);
            if (!info.Exists || info.Length > MaxFileList)
            {
                return null;
            }

            using var doc = JsonDocument.Parse(File.ReadAllBytes(MarkerPath));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || Text(root, "build") is not { } build || !IsBuild(build)
                || Text(root, "manifestSha256") is not { } manifest
                || !root.TryGetProperty("core", out var core) || core.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var paths = new List<string>();
            foreach (var item in core.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is { } path && IsPackPath(path))
                {
                    paths.Add(path);
                }
            }

            return (build, manifest, paths);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>The marker, written in one move after every file of the build is checked: the switch to it.</summary>
    private bool WriteMarker(string build, string manifestSha256, IEnumerable<string> core)
    {
        try
        {
            var paths = core.ToList();
            var temp = TempPath();
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
            {
                ["build"] = build,
                ["manifestSha256"] = manifestSha256,
                ["core"] = paths,
            }));
            File.Move(temp, MarkerPath, overwrite: true);
            var pinned = new HashSet<string>(
                paths.Select(p => Path.GetFullPath(Path.Combine(_root, build, p))),
                StringComparer.OrdinalIgnoreCase);
            lock (_preloadGate)
            {
                _pinned = pinned;
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("3D replay: could not write the pack's download marker", ex);
            return false;
        }
    }

    /// <summary>Every build folder of the cache but <paramref name="keep"/> (a page still reading a file keeps it).</summary>
    private void RemoveBuilds(string? keep)
    {
        try
        {
            if (!Directory.Exists(_root))
            {
                return;
            }

            foreach (var folder in new DirectoryInfo(_root).EnumerateDirectories())
            {
                if (IsBuild(folder.Name) && !string.Equals(folder.Name, keep, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        folder.Delete(recursive: true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        Diag.Info($"3D replay: the old pack build {folder.Name} is still in use; it goes with the cache's limit");
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The cache's folder itself is unreadable: nothing to remove.
        }
    }
}
