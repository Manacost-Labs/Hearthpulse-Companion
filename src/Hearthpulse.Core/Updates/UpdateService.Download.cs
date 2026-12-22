using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Core.Updates;

public static partial class UpdateService
{
    /// <summary>Where a downloaded update waits until the app closes. Shared with the next run, so it is downloaded once.</summary>
    public static string StagedPath(UpdateInfo info) => Path.Combine(AppPaths.Root, "updates", info.AssetName);

    /// <summary>Downloads the release file; returns the staged path, or null when it could not be fetched.</summary>
    public static Task<string?> DownloadAsync(HttpClient http, UpdateInfo info, CancellationToken cancellationToken = default) =>
        DownloadAsync(http, info, null, cancellationToken);

    /// <summary>How often a download reports its progress at most.</summary>
    internal static readonly TimeSpan ProgressStep = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// <see cref="DownloadAsync(HttpClient, UpdateInfo, CancellationToken)"/> that reports the bytes received: at the
    /// start, at most every <see cref="ProgressStep"/>, and once at the end (received = total).
    /// </summary>
    internal static async Task<string?> DownloadAsync(HttpClient http, UpdateInfo info, Action<UpdateProgress>? progress, CancellationToken cancellationToken)
    {
        // The setup runs silently, so a file that cannot be checked against the published one is never downloaded.
        if (info.Sha256 is null)
        {
            Diag.Info(UnverifiedMessage(info));
            // A copy an older build downloaded without a check would only take space (about 100 MB).
            TryDelete(StagedPath(info));
            return null;
        }

        try
        {
            var staged = StagedPath(info);
            var existing = new FileInfo(staged);
            if (existing.Exists && existing.Length > 0)
            {
                if (await MatchesDigestAsync(staged, info, cancellationToken).ConfigureAwait(false))
                {
                    return staged;
                }

                File.Delete(staged);
            }

            // The file staged before (an older release) stays until this one is in place: the app can still install it.
            Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
            var part = staged + ".part";
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromMinutes(30));
            using (var response = await http.GetAsync(info.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                {
                    return null;
                }

                var total = response.Content.Headers.ContentLength;
                var source = await response.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
                await using var sourceScope = source.ConfigureAwait(false);
                var file = File.Create(part);
                await using var fileScope = file.ConfigureAwait(false);
                await CopyWithProgressAsync(source, file, info.Version, total, progress, cts.Token).ConfigureAwait(false);
            }

            // The setup runs silently, so a file that is not exactly the published one is never kept.
            if (!await MatchesDigestAsync(part, info, cancellationToken).ConfigureAwait(false))
            {
                Diag.Info($"Update {info.Version} failed its checksum and was discarded.");
                File.Delete(part);
                return null;
            }

            File.Move(part, staged, overwrite: true);
            ClearDownloadMark(staged);
            Diag.Info($"Update {info.Version} downloaded ({info.AssetName}).");
            return staged;
        }
        // The 30-minute limit is a failed download; the caller's own cancellation is not, and goes up to it.
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            Diag.Error("Update download failed", ex);
            return null;
        }
    }

    private static async Task CopyWithProgressAsync(Stream source, Stream target, string version, long? total, Action<UpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long received = 0;
        var clock = Stopwatch.StartNew();
        var last = TimeSpan.Zero;
        Report(progress, new UpdateProgress(version, 0, total));
        int read;
        while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            received += read;
            if (progress is not null && clock.Elapsed - last >= ProgressStep)
            {
                last = clock.Elapsed;
                Report(progress, new UpdateProgress(version, received, total));
            }
        }

        Report(progress, new UpdateProgress(version, received, total ?? received));
    }

    /// <summary>A progress callback that throws is logged; the download goes on.</summary>
    private static void Report(Action<UpdateProgress>? progress, UpdateProgress value)
    {
        if (progress is null)
        {
            return;
        }

        try
        {
            progress(value);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Diag.Error("Update: reporting the download progress failed", ex);
        }
    }

    /// <summary>True only when the file has the SHA-256 the release publishes; false when the release publishes none.</summary>
    private static async Task<bool> MatchesDigestAsync(string path, UpdateInfo info, CancellationToken cancellationToken)
    {
        if (info.Sha256 is null)
        {
            return false;
        }

        var stream = File.OpenRead(path);
        await using var streamScope = stream.ConfigureAwait(false);
        var hash = await System.Security.Cryptography.SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexStringLower(hash) == info.Sha256;
    }

    /// <summary>
    /// Removes from the updates folder the downloads of versions up to the running one (installed already) and downloads
    /// that never finished. A newer version waiting for the app to close stays, and so does a file with no version in its name.
    /// </summary>
    internal static void CleanUpDownloads(string folder, string runningVersion, DateTime utcNow)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in new DirectoryInfo(folder).GetFiles("hearthpulse*", new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive }))
        {
            // Another running copy may be downloading: its limit is 30 minutes.
            var version = VersionInName().Match(file.Name);
            var unfinished = file.Extension == ".part" && utcNow - file.LastWriteTimeUtc > TimeSpan.FromHours(1);
            if (unfinished || (version.Success && CompareVersions(version.Value, runningVersion) <= 0))
            {
                TryDelete(file.FullName);
            }
        }
    }

    [GeneratedRegex(@"(?<=[-_])\d{1,5}\.\d{1,5}\.\d{1,5}", RegexOptions.CultureInvariant)]
    private static partial Regex VersionInName();

    /// <summary>Earlier downloads are a hundred megabytes each and are never needed again.</summary>
    private static void DeleteOldDownloads(string keep)
    {
        if (!Directory.Exists(Path.GetDirectoryName(keep)))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(Path.GetDirectoryName(keep)!))
        {
            if (!string.Equals(file, keep, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _ = ex;
                }
            }
        }
    }
}
