using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Hearthpulse.Core.Accounts;

/// <summary>The queue's files: reading them back after a crash, and writing them atomically.</summary>
public sealed partial class ProfileUploadQueue
{
    private void Load()
    {
        RemoveLeftoverTemps();
        try
        {
            if (File.Exists(_path))
            {
                JsonNode? parsed;
                try
                {
                    parsed = JsonNode.Parse(File.ReadAllText(_path));
                }
                catch (JsonException ex)
                {
                    // Kept for a look instead of overwritten by the next write. Its owner is unknown now, so the next sign-in
                    // starts the queue over; a backfill finds the games in the history again.
                    Diag.Error("profile upload: queue file unreadable, kept as .corrupt, starting empty", ex);
                    KeepAside();
                    return;
                }

                if (parsed is not JsonObject root || (int?)root["version"] != FormatVersion)
                {
                    Diag.Info("profile upload: queue file in an unknown format, starting empty");
                    DeleteSettledFile();
                    return;
                }

                _owner = (string?)root["owner"];
                _backfillAfter = (long?)root["backfillAfter"];
                _dropped = Math.Max(0, (int?)root["dropped"] ?? 0);
                foreach (var node in root["pending"] as JsonArray ?? [])
                {
                    if (Read(node) is { } read && !_index.ContainsKey(read.Event.EventId))
                    {
                        _index[read.Event.EventId] = _pending.AddLast(new Item(read.Event, read.NotBefore, Bytes(read.Event), ++_version));
                    }
                }

                foreach (var node in root["parked"] as JsonArray ?? [])
                {
                    if (Read(node) is { } read && (string?)node!["code"] is { Length: > 0 } code && !_parkedIndex.ContainsKey(read.Event.EventId)
                        && !_index.ContainsKey(read.Event.EventId))
                    {
                        _parkedIndex[read.Event.EventId] = _parked.AddLast(new ParkedItem(read.Event, code, read.NotBefore));
                    }
                }
            }

            LoadSettled();

            // A crash after the settled ids were appended but before the queue was written: those are done.
            var done = _pending.Where(p => _settled.ContainsKey(p.Event.EventId)).ToList();
            foreach (var item in done)
            {
                _pending.Remove(_index[item.Event.EventId]);
                _index.Remove(item.Event.EventId);
            }

            if (done.Count > 0)
            {
                Diag.Info($"profile upload: {done.Count.ToString(CultureInfo.InvariantCulture)} queued games were already settled (the app closed before the queue was written)");
                _dirty = true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or FormatException)
        {
            Diag.Error("profile upload: queue file unreadable, starting empty", ex);
        }
    }

    private static (ProfileEvent Event, DateTime NotBefore)? Read(JsonNode? node)
    {
        if (node is JsonObject item && (string?)item["eventId"] is { Length: > 0 } id && (string?)item["type"] is { Length: > 0 } type
            && (string?)item["occurredAt"] is { Length: > 0 } at && item["payload"] is JsonObject payload)
        {
            var notBefore = DateTime.TryParse((string?)item["notBefore"], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var nb)
                ? nb
                : DateTime.MinValue;
            return (new ProfileEvent(id, type, at, (JsonObject)payload.DeepClone()), notBefore);
        }

        return null;
    }

    private static int Bytes(ProfileEvent e) => Encoding.UTF8.GetByteCount(e.ToJson().ToJsonString()) + 1;

    private void LoadSettled()
    {
        if (!File.Exists(_settledPath))
        {
            return;
        }

        foreach (var line in File.ReadLines(_settledPath))
        {
            // "id" (accepted) or "id<TAB>R:CODE" / "id<TAB>W:CODE". A line torn by a crash is not an id and is skipped.
            var tab = line.IndexOf('\t', StringComparison.Ordinal);
            var id = tab < 0 ? line : line[..tab];
            if (!Guid.TryParseExact(id, "D", out _))
            {
                continue;
            }

            var outcome = tab < 0 ? null : line[(tab + 1)..] is { Length: > 2 } o ? o : null;
            if (_settled.TryAdd(id, outcome))
            {
                _settledOrder.AddLast(id);
            }
        }

        // The append-only file grows; past the bound it is rewritten with the newest ids.
        if (_settled.Count > MaxSettled)
        {
            while (_settled.Count > MaxSettled && _settledOrder.First is { } oldest)
            {
                _settled.Remove(oldest.Value);
                _settledOrder.RemoveFirst();
            }

            WriteAtomically(_settledPath, string.Concat(_settledOrder.Select(id => (_settled[id] is { } o ? id + "\t" + o : id) + "\n")));
        }
    }

    // Under the lock.
    private void FlushLocked()
    {
        if (!_dirty)
        {
            return;
        }

        static JsonObject Json(ProfileEvent e, DateTime notBefore)
        {
            var json = e.ToJson();
            json.Remove("schemaVersion");
            json["notBefore"] = notBefore.ToString("O", CultureInfo.InvariantCulture);
            return json;
        }

        var root = new JsonObject
        {
            ["version"] = FormatVersion,
            ["owner"] = _owner,
            ["backfillAfter"] = _backfillAfter,
            ["pending"] = new JsonArray([.. _pending.Select(p => (JsonNode)Json(p.Event, p.NotBefore))]),
        };
        if (_parked.Count > 0)
        {
            root["parked"] = new JsonArray([.. _parked.Select(p =>
            {
                var json = Json(p.Event, p.At);
                json["code"] = p.Code;
                return (JsonNode)json;
            })]);
        }

        if (_dropped > 0)
        {
            root["dropped"] = _dropped;
        }

        if (WriteAtomically(_path, root.ToJsonString()))
        {
            _dirty = false;
        }
    }

    // Under the lock.
    private void AppendSettled(List<string> lines)
    {
        if (lines.Count == 0)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_settledPath))!);
            using var stream = new FileStream(_settledPath, FileMode.Append, FileAccess.Write, FileShare.Read);
            stream.Write(Encoding.UTF8.GetBytes(string.Concat(lines.Select(l => l + "\n"))));
            stream.Flush(flushToDisk: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("profile upload: saving settled ids failed", ex);
        }
    }

    private void DeleteSettledFile()
    {
        try
        {
            File.Delete(_settledPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("profile upload: clearing settled ids failed", ex);
        }
    }

    private void KeepAside()
    {
        try
        {
            File.Move(_path, _path + ".corrupt", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("profile upload: keeping the unreadable queue file aside failed", ex);
        }
    }

    // A crash between writing a temp file and moving it leaves "profile-upload.json.<guid>.tmp" behind.
    private void RemoveLeftoverTemps()
    {
        try
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(_path))!;
            if (!Directory.Exists(folder))
            {
                return;
            }

            foreach (var temp in Directory.EnumerateFiles(folder, Path.GetFileName(_path) + ".*.tmp"))
            {
                File.Delete(temp);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("profile upload: removing leftover temp files failed", ex);
        }
    }

    private static bool WriteAtomically(string path, string text)
    {
        var temp = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(Encoding.UTF8.GetBytes(text));
                // On the disk before the move replaces the old file: a power cut never leaves an empty queue file.
                stream.Flush(flushToDisk: true);
            }

            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("profile upload: saving the queue failed", ex);
            try
            {
                File.Delete(temp);
            }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException)
            {
            }

            return false;
        }
    }
}
