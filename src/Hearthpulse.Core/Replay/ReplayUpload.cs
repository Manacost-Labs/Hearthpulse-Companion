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

    /// <summary>The upload text of a replay, or null when it does not pass the Share filter.</summary>
    public static string? Prepare(string text, CardDb cards)
    {
        if (ReplayImport.Sanitize(text, cards, out _, dateOnly: true) is not { } clean)
        {
            return null;
        }

        var lines = clean.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var constructed = lines.Length > 1 && lines[1].Contains("\"kind\":\"constructed\"", StringComparison.Ordinal);
        var kept = lines.Where((line, index) => index < 2 || !constructed || !(line.StartsWith("N ", StringComparison.Ordinal) || line.StartsWith("K ", StringComparison.Ordinal)));
        return string.Join('\n', kept);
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

    // A server reply is authoritative even when saving the local index fails. Merge these changes into the
    // next successful read, and persist them with the next write. A null value records an acknowledged deletion.
    private readonly Dictionary<string, ReplayUploadResult?> _pending = new(StringComparer.Ordinal);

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

    private Index Refresh()
    {
        var disk = Load();
        var links = disk ?? new Dictionary<string, ReplayUploadResult>(Current.Links, StringComparer.Ordinal);
        MergePending(links);
        var index = new Index(links, disk is not null);
        Volatile.Write(ref _current, index);
        return index;
    }

    private void MergePending(Dictionary<string, ReplayUploadResult> links)
    {
        foreach (var (key, upload) in _pending)
        {
            if (upload is null)
            {
                links.Remove(key);
            }
            else
            {
                links[key] = upload;
            }
        }
    }

    public bool Set(string key, ReplayUploadResult? upload)
    {
        lock (_gate)
        {
            _pending[key] = upload;
            var index = Refresh();
            if (!index.Readable)
            {
                return false;
            }

            var temp = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                File.WriteAllText(temp, JsonSerializer.Serialize(index.Links, Json));
                File.Move(temp, path, overwrite: true);
                _pending.Clear();
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Diag.Error("Saving the uploaded replays failed", ex);
                try
                {
                    File.Delete(temp);
                }
                catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
                {
                    Diag.Info($"Leftover {temp}: {cleanup.Message}");
                }

                return false;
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
