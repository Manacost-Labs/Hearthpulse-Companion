namespace Hearthpulse.Core;

/// <summary>
/// Keeps the cache folder from growing without end; run once per start, off the UI thread. Only files the app itself
/// writes as a cache are removed: what is gone is downloaded again when needed. Limits and sizes: <c>docs/local-data.md</c>.
/// </summary>
public static class CacheCleanup
{
    /// <summary>Renders kept for the pool and card browsers, some 4,000 of the site's; the least recently used go first.</summary>
    public const long BrowseBytes = 100 * Megabyte;

    /// <summary>All other art (rows, portraits, backdrops, card previews) kept; the least recently used go first.</summary>
    public const long ArtBytes = 100 * Megabyte;

    /// <summary>Downloaded answers kept (<c>api</c>, <c>pool</c>); a full set of today's is some 3 MB.</summary>
    public const long AnswerBytes = 50 * Megabyte;

    /// <summary>A web view profile above this is dropped as a whole; a fresh one is some 10 MB.</summary>
    public const long WebProfileBytes = 32 * Megabyte;

    /// <summary>A portrait or backdrop larger than this is an original an earlier version kept: a fresh download is stored small.</summary>
    public const long OriginalArtBytes = Megabyte;

    /// <summary>The folder of the replay player's web view (<see cref="Replay3D.PlayerWebProfile"/>).</summary>
    internal const string WebProfile = "webview2";

    private const long Megabyte = 1024 * 1024;

    /// <summary>A temporary file older than this was left by a write that never finished (a crash, a full disk).</summary>
    public static readonly TimeSpan OrphanAge = TimeSpan.FromHours(1);

    /// <summary>An answer not renewed for this long is of a page, a filter or a language nobody opens any more.</summary>
    public static readonly TimeSpan UnusedAge = TimeSpan.FromDays(30);

    /// <summary>
    /// Old answers go only when others were renewed this recently: without a connection nothing is renewed, and what is on
    /// the disk is all there is.
    /// </summary>
    public static readonly TimeSpan RenewedAge = TimeSpan.FromDays(2);

    /// <summary>How long after the start the clean-up waits: the first minutes belong to the pages and the day's downloads.</summary>
    private static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(2);

    /// <summary>What a clean-up removed.</summary>
    public sealed record Result(int Files, long Bytes);

    /// <summary><see cref="Run()"/> once the start is over.</summary>
    public static async Task RunAfterStartAsync()
    {
        await Task.Delay(StartDelay).ConfigureAwait(false);
        await Task.Run(Run).ConfigureAwait(false);
    }

    /// <summary>Cleans <see cref="AppPaths.Cache"/>. Never throws.</summary>
    public static Result Run() => Run(AppPaths.Cache, DateTime.UtcNow);

    /// <summary>
    /// Removes the Battlegrounds meta cache of versions before the Hearthpulse API (<c>cache/meta</c>, up to 150 MB, no
    /// longer read), replay copies made for Share after a day and work folders of a broken log import
    /// (<c>docs/replay-library.md</c>), temporary files of unfinished writes, a web view profile that outgrew its limit,
    /// and the images, answers and card lists beyond theirs.
    /// </summary>
    public static Result Run(string cache, DateTime utcNow)
    {
        var run = new Cleaning(utcNow);
        try
        {
            var root = new DirectoryInfo(cache);
            if (!root.Exists)
            {
                return new Result(0, 0);
            }

            run.DeleteTree(new DirectoryInfo(Path.Combine(cache, "meta")));
            // Replay copies made for Share (kept a day) and work folders a Power.log import left (a crash mid-import).
            run.DeleteOldFolders(new DirectoryInfo(Path.Combine(cache, "share")), Replay.ReplayShare.KeepFor);
            run.DeleteOldFolders(new DirectoryInfo(Path.Combine(cache, "import")), OrphanAge);
            // Before the search through all folders: the browser's own files are not ours to pick from.
            run.TrimWebProfile(root);
            run.DeleteOrphans(root);
            run.TrimImages(new DirectoryInfo(Path.Combine(cache, "images")));
            run.TrimAnswers(Files(new DirectoryInfo(Path.Combine(cache, "api"))).Concat(Files(new DirectoryInfo(Path.Combine(cache, "pool")))));
            // Of each kind on its own: a renewed list of names is no reason to drop the only list of cards.
            foreach (var lists in root.EnumerateFiles("card*.json*").Where(f => f.Extension != ".tmp").ToLookup(f => f.Name.Split('.')[0], StringComparer.Ordinal))
            {
                run.DeleteUnused([.. lists]);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("Cache clean-up stopped", ex);
        }

        if (run.Files > 0)
        {
            Diag.Info($"Cache clean-up removed {run.Files} file(s), {run.Bytes / 1048576.0:N1} MB");
        }

        return new Result(run.Files, run.Bytes);
    }

    private static IEnumerable<FileInfo> Files(DirectoryInfo folder) =>
        folder.Exists ? folder.EnumerateFiles("*", SearchOption.AllDirectories).Where(f => f.Extension != ".tmp") : [];

    /// <summary>One clean-up and what it removed so far.</summary>
    private sealed class Cleaning(DateTime utcNow)
    {
        public int Files { get; private set; }

        public long Bytes { get; private set; }

        public void DeleteTree(DirectoryInfo folder)
        {
            if (!folder.Exists)
            {
                return;
            }

            foreach (var file in folder.EnumerateFiles("*", SearchOption.AllDirectories))
            {
                Delete(file);
            }

            foreach (var sub in folder.EnumerateDirectories("*", SearchOption.AllDirectories).Reverse().Append(folder))
            {
                TryDeleteEmpty(sub);
            }
        }

        public void DeleteOldFolders(DirectoryInfo parent, TimeSpan age)
        {
            foreach (var old in parent.Exists ? parent.EnumerateDirectories().Where(d => utcNow - d.CreationTimeUtc > age).ToList() : [])
            {
                DeleteTree(old);
            }
        }

        public void DeleteOrphans(DirectoryInfo root)
        {
            var folders = root.EnumerateDirectories().Where(d => !d.Name.StartsWith(WebProfile, StringComparison.Ordinal));
            foreach (var temp in root.EnumerateFiles("*.tmp")
                         .Concat(folders.SelectMany(d => d.EnumerateFiles("*.tmp", SearchOption.AllDirectories))))
            {
                if (utcNow - temp.LastWriteTimeUtc > OrphanAge)
                {
                    Delete(temp);
                }
            }
        }

        /// <summary>Drops the whole profile above its limit. Renamed first: that fails, and changes nothing, while a browser has it open.</summary>
        public void TrimWebProfile(DirectoryInfo root)
        {
            var profile = new DirectoryInfo(Path.Combine(root.FullName, WebProfile));
            if (profile.Exists && profile.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length) > WebProfileBytes)
            {
                try
                {
                    profile.MoveTo(Path.Combine(root.FullName, $"{WebProfile}.{Guid.NewGuid():N}.old"));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Diag.Debug("The replay player's web profile is in use, not cleaned: " + ex.GetType().Name);
                }
            }

            // Also what a start that was cut short left.
            foreach (var old in root.EnumerateDirectories(WebProfile + ".*.old").ToList())
            {
                DeleteTree(old);
            }
        }

        public void TrimImages(DirectoryInfo images)
        {
            if (!images.Exists)
            {
                return;
            }

            var site = Path.Combine(images.FullName, "manacost");
            foreach (var kind in new[] { "portrait", "splash" })
            {
                foreach (var original in CacheCleanup.Files(new DirectoryInfo(Path.Combine(site, kind))).Where(f => f.Length > OriginalArtBytes).ToList())
                {
                    Delete(original);
                }
            }

            var art = CacheCleanup.Files(images).ToLookup(f => f.DirectoryName == Path.Combine(site, "pool")
                || f.Directory!.Name.StartsWith("render-", StringComparison.Ordinal));
            KeepWithin(art[true], BrowseBytes);
            KeepWithin(art[false], ArtBytes);
        }

        public void TrimAnswers(IEnumerable<FileInfo> answers) => KeepWithin(DeleteUnused([.. answers]), AnswerBytes);

        /// <summary>Removes the files not renewed for <see cref="UnusedAge"/>, when others were (<see cref="RenewedAge"/>); returns the rest.</summary>
        public List<FileInfo> DeleteUnused(List<FileInfo> files)
        {
            if (!files.Exists(f => utcNow - f.LastWriteTimeUtc < RenewedAge))
            {
                return files;
            }

            var unused = files.ToLookup(f => utcNow - f.LastWriteTimeUtc > UnusedAge);
            foreach (var file in unused[true])
            {
                Delete(file);
            }

            return [.. unused[false]];
        }

        private void KeepWithin(IEnumerable<FileInfo> files, long budget)
        {
            long kept = 0;
            foreach (var file in files.OrderByDescending(LastUsed))
            {
                kept += file.Length;
                if (kept > budget)
                {
                    Delete(file);
                }
            }
        }

        /// <summary>Windows may not record reads (a setting of the volume): then the time of the download decides.</summary>
        private static DateTime LastUsed(FileInfo file) =>
            file.LastAccessTimeUtc > file.LastWriteTimeUtc ? file.LastAccessTimeUtc : file.LastWriteTimeUtc;

        private void Delete(FileInfo file)
        {
            try
            {
                var length = file.Length;
                file.Delete();
                Files++;
                Bytes += length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // In use (another instance, an antivirus scan): the next start tries again.
            }
        }

        private static void TryDeleteEmpty(DirectoryInfo dir)
        {
            try
            {
                dir.Delete(recursive: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Not empty (a file in use): left for the next start.
            }
        }
    }
}
