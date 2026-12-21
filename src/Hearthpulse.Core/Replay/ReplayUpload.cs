using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Core.Replay;

/// <summary>The site's answer to an upload: the replay's id, its public link and the token that deletes it.</summary>
public sealed record ReplayUploadResult(string Id, string Url, string DeleteToken)
{
    public DateTime UploadedAt { get; init; } = DateTime.UtcNow;

    internal static ReplayUploadResult? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object
                   && root.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() is { Length: 10 } idText
                   && root.TryGetProperty("url", out var url) && url.ValueKind == JsonValueKind.String && url.GetString() is { } urlText
                   && Uri.TryCreate(urlText, UriKind.Absolute, out var link) && link.Scheme == Uri.UriSchemeHttps
                   && root.TryGetProperty("deleteToken", out var token) && token.ValueKind == JsonValueKind.String && token.GetString() is { Length: > 0 } tokenText
                ? new ReplayUploadResult(idText, urlText, tokenText)
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// Web replays (plan 2.2): what the app uploads when the player presses "Upload to the site" on a replay card. The
/// copy is the Share copy (<see cref="ReplayImport.Sanitize"/>, date only, no names) without the post-game part of a
/// Constructed game (<c>N</c>/<c>K</c>: opponent cards the log revealed, which the player may never have seen), gzip in
/// base64. The site checks it again (docs/web-replays.md). Uploads are remembered in <c>replays\uploads.json</c>
/// (<see cref="ReplayUploads"/>), so the card can show the link and delete the replay from the site.
/// </summary>
public static class ReplayUpload
{
    /// <summary>The site keeps an uploaded replay this long (its privacy policy).</summary>
    public const int KeepDays = 180;

    /// <summary>
    /// Constructed tags the site's filter does not take yet (docs/web-replays.md): a line with one would reject the whole
    /// upload. They stay in the local file and its Share copy. A Battlegrounds sigil's EXHAUSTED is not touched. Without
    /// them the upload does not claim the play details either (<see cref="ReplaySummary.PlayDetails"/>): a reader would
    /// show every location ready and every secret out of its sheath. Both go once the site takes the tags.
    /// </summary>
    private static readonly string[] NotOnSite = ["SECRET_LOCKED", "EXHAUSTED", "LOCATION_ACTION_COOLDOWN", "FATIGUE"];

    /// <summary>The upload text of a replay, or null when it does not pass the Share filter.</summary>
    public static string? Prepare(string text, CardDb cards)
    {
        if (ReplayImport.Sanitize(text, cards, out _, dateOnly: true) is not { } clean)
        {
            return null;
        }

        var lines = clean.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var constructed = lines.Length > 1 && lines[1].Contains("\"kind\":\"constructed\"", StringComparison.Ordinal);
        var kept = new List<string>(lines.Length);
        var dropped = false;
        foreach (var (line, index) in lines.Select((line, index) => (line, index)))
        {
            if (index < 2 || !constructed)
            {
                kept.Add(line);
            }
            else if (!(line.StartsWith("N ", StringComparison.Ordinal) || line.StartsWith("K ", StringComparison.Ordinal)))
            {
                var site = ForSite(line);
                dropped |= site != line;
                if (site is not null)
                {
                    kept.Add(site);
                }
            }
        }

        if (constructed && JsonSerializer.Deserialize<ReplayHeader>(kept[1], ReplayFile.Json) is { Summary: { PlayDetails: not null } summary } header)
        {
            kept[1] = JsonSerializer.Serialize(header with { Summary = summary with { PlayDetails = null } }, ReplayFile.Json);
        }

        var upload = string.Join('\n', kept);
        // The header counts the events: the filter counts them again.
        return dropped ? ReplayImport.Sanitize(upload, cards, out _, dateOnly: true) : upload;
    }

    /// <summary>An event line without the tags in <see cref="NotOnSite"/>; null for a line that sets one.</summary>
    private static string? ForSite(string line)
    {
        var tokens = line.Split(' ');
        if (tokens[0] == "V" && tokens.Length > 2)
        {
            return NotOnSite.Contains(tokens[2], StringComparer.Ordinal) ? null : line;
        }

        return tokens[0] == "E" && tokens.Any(Unknown) ? string.Join(' ', tokens.Where(t => !Unknown(t))) : line;

        static bool Unknown(string token) => NotOnSite.Any(tag => token.StartsWith(tag + "=", StringComparison.Ordinal));
    }

    /// <summary>Gzip, then base64: the body the site takes.</summary>
    public static string Encode(string text)
    {
        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.SmallestSize))
        {
            gzip.Write(Encoding.UTF8.GetBytes(text));
        }

        return Convert.ToBase64String(buffer.ToArray());
    }
}

/// <summary>
/// The replays this app uploaded (<c>replays\uploads.json</c>), by <see cref="KeyOf"/>. Thread-safe; written through a
/// temporary file, so a broken write never loses the delete tokens; failures are logged. Call it off the UI thread.
/// </summary>
public sealed class ReplayUploads(string path)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly Lock _gate = new();

    /// <summary>
    /// The key of a game: Recent and Saved hold the same game under the same file name (Saved is its starred copy),
    /// so they share it; Imported replays are never uploaded.
    /// </summary>
    public static string KeyOf(ReplayShelf shelf, string fileName) =>
        (shelf == ReplayShelf.Imported ? "imported/" : "games/") + fileName;

    // Keep an acknowledged change across I/O errors. A deletion refers to one publication, not the file forever.
    private sealed class Change
    {
        private readonly HashSet<(string Id, string Url, string Token)> _deleted = [];
        private ReplayUploadResult? _upload;

        // A legacy entry without uploadedAt gets a fresh default date on each read. Its credentials identify it.
        private static (string Id, string Url, string Token) Identity(ReplayUploadResult item) =>
            (item.Id, item.Url, item.DeleteToken);

        public void Record(ReplayUploadResult item, bool remove)
        {
            if (!remove)
            {
                _upload = item;
                return;
            }

            _deleted.Add(Identity(item));
            if (_upload is not null && Identity(_upload) == Identity(item))
            {
                _upload = null;
            }
        }

        public bool Apply(Dictionary<string, ReplayUploadResult> links, string key, bool displaying)
        {
            // Apply the acknowledged deletes before a new upload of the same replay, even across a failed write.
            if (links.TryGetValue(key, out var saved) && _deleted.Contains(Identity(saved)))
            {
                links.Remove(key);
                saved = null;
            }

            if (_upload is null)
            {
                return true;
            }

            if (!displaying && saved is not null && Identity(saved) != Identity(_upload))
            {
                return false;
            }

            links[key] = _upload;
            return true;
        }
    }

    private readonly Dictionary<string, Change> _pending = new(StringComparer.Ordinal);

    public sealed record Index(IReadOnlyDictionary<string, ReplayUploadResult> Links, bool Readable);
    private Index _current = new(new Dictionary<string, ReplayUploadResult>(StringComparer.Ordinal), true);

    /// <summary>The latest completed read or write. The UI can use it without touching disk or waiting on I/O.</summary>
    public Index Current => Volatile.Read(ref _current);

    /// <summary>Reads the index once for the whole tab. A read failure preserves the last known links.</summary>
    public IReadOnlyDictionary<string, ReplayUploadResult> All()
    {
        lock (_gate)
        {
            return Refresh().Links;
        }
    }

    public ReplayUploadResult? Get(string key) => All().GetValueOrDefault(key);

    /// <summary>No upload or removal can proceed on an unreadable index. A missing file is a new library.</summary>
    public IReadOnlyDictionary<string, ReplayUploadResult>? ReadForWrite()
    {
        lock (_gate)
        {
            return Refresh() is { Readable: true } index ? index.Links : null;
        }
    }

    private Index Refresh() => Show(Load());

    private Index Show(Dictionary<string, ReplayUploadResult>? disk)
    {
        var links = disk ?? new Dictionary<string, ReplayUploadResult>(Current.Links, StringComparer.Ordinal);
        // Keep a pending upload and its delete token accessible in this instance. Never save it over another
        // instance's link. Removing it reveals the other link again.
        foreach (var (key, change) in _pending)
        {
            change.Apply(links, key, displaying: true);
        }

        var index = new Index(links, disk is not null);
        Volatile.Write(ref _current, index);
        return index;
    }

    public bool Set(string key, ReplayUploadResult? upload) =>
        upload is not null ? ChangeIndex(key, upload, remove: false)
            : Current.Links.TryGetValue(key, out var known) && Remove(key, known);

    /// <summary>Call with the exact publication used for the successful DELETE, even if a refresh landed meanwhile.</summary>
    public bool Remove(string key, ReplayUploadResult deleted) => ChangeIndex(key, deleted, remove: true);

    private bool ChangeIndex(string key, ReplayUploadResult item, bool remove)
    {
        lock (_gate)
        {
            if (!_pending.TryGetValue(key, out var change))
            {
                _pending[key] = change = new Change();
            }

            change.Record(item, remove);
            var temp = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                using var lease = LockFile();
                if (Load() is not { } disk)
                {
                    Show(null);
                    return false;
                }

                var applied = new List<string>(_pending.Count);
                foreach (var (file, pending) in _pending)
                {
                    if (pending.Apply(disk, file, displaying: false))
                    {
                        applied.Add(file);
                    }
                }

                File.WriteAllText(temp, JsonSerializer.Serialize(disk, Json));
                File.Move(temp, path, overwrite: true);
                foreach (var file in applied)
                {
                    _pending.Remove(file);
                }

                Show(disk);
                return !_pending.ContainsKey(key);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Diag.Error("Saving the uploaded replays failed", ex);
                Show(null);
                try
                {
                    File.Delete(temp);
                }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
                {
                    Diag.Info($"Replay index cleanup failed ({cleanup.GetType().Name})");
                }

                return false;
            }
        }
    }

    // Only the local read-modify-rename holds the lock. Other instances may still read a complete old snapshot.
    private FileStream LockFile()
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (attempt < 6)
            {
                Thread.Sleep(10 << attempt);
            }
        }
    }

    private Dictionary<string, ReplayUploadResult>? Load()
    {
        try
        {
            var all = JsonSerializer.Deserialize<Dictionary<string, ReplayUploadResult>>(File.ReadAllText(path), Json);
            return all is not null && all.Values.All(item => item is { Id.Length: > 0, Url.Length: > 0, DeleteToken.Length: > 0 })
                ? all
                : null;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new(StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Diag.Error("Reading the uploaded replays failed", ex);
            return null;
        }
    }
}
