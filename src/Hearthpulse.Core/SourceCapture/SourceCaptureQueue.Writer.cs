using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Hearthpulse.Core.SourceCapture;

/// <summary>The spool's writer: admitted records go to the chunk files in batches, and to the device now and then.</summary>
public sealed partial class SourceCaptureQueue
{
    /// <summary>Records written to disk in one go at most.</summary>
    private const int MaxBatch = 1024;

    /// <summary>How much of a game in progress a power cut may take.</summary>
    internal static readonly TimeSpan DeviceFlushInterval = TimeSpan.FromSeconds(30);

    /// <summary>The chunk with records not yet forced onto the device, and since when (writer only, under the disk gate).</summary>
    private string? _unflushed;
    private long _flushedAt;

    /// <summary>Flushes of chunk files to the device so far (tests).</summary>
    internal int DeviceFlushes { get; private set; }

    private async Task PumpAsync()
    {
        var batch = new List<SourceCaptureFrame>();
        Command? held = null;
        while (held is not null || await _commands.Reader.WaitToReadAsync().ConfigureAwait(false))
        {
            var command = held;
            held = null;
            if (command is null && !_commands.Reader.TryRead(out command)) continue;
            batch.Clear();
            if (command.Frame is { } first)
            {
                // What is already waiting of the same capture goes to disk in one write.
                batch.Add(first);
                while (batch.Count < MaxBatch && _commands.Reader.TryRead(out var next))
                {
                    if (next.Frame is not { } frame || frame.CaptureId != first.CaptureId || next.Generation != command.Generation) { held = next; break; }
                    batch.Add(frame);
                }
            }

            await _disk.WaitAsync().ConfigureAwait(false);
            try
            {
                if (batch.Count > 0 && command.Generation == _store.Generation)
                {
                    bool failed;
                    lock (_gate) failed = _failed.Contains(batch[0].CaptureId);
                    if (failed) DeleteCapture(batch[0].CaptureId);
                    else Append(batch);
                }
                if (command.Done is not null) FlushToDevice();
                if (command.Done is not null || _store.Dropped != Interlocked.Read(ref _dropped)) SaveStore();
                command.Done?.TrySetResult();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                if (batch.Count > 0) { lock (_gate) _failed.Add(batch[0].CaptureId); }
                Interlocked.Increment(ref _dropped); SetStatus("disk_error");
                command.Done?.TrySetException(new IOException("Source spool is unavailable."));
            }
            finally { _disk.Release(); }
        }

        // Closed in the middle of a game: what it has is recovered at the next start.
        try { FlushToDevice(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { SetStatus("disk_error"); }
    }

    /// <summary>Appends records of one capture: one write per chunk file they reach.</summary>
    private void Append(List<SourceCaptureFrame> frames)
    {
        var id = frames[0].CaptureId;
        if (!SourceCaptureTokens.Hex(id, 32)) throw new InvalidDataException("Invalid capture key.");
        var stored = DirectoryBytes();
        string? path = null;
        var index = 0;
        long length = 0;
        using var pending = new MemoryStream();
        foreach (var frame in frames)
        {
            var bytes = Encoding.UTF8.GetBytes(frame.Record.ToJson() + "\n");
            if (bytes.Length > MaxLineBytes || stored + bytes.Length > _maxBytes) { Drop(id, "dropped_local"); return; }
            if (!_manifests.TryGetValue(id, out var manifest))
            {
                if (frame.Record.Kind != "start" || frame.Record.Seq != 0) { Drop(id, "invalid"); return; }
                Directory.CreateDirectory(CaptureDir(id));
                manifest = new(_store.Iid!, _store.Generation!, id, frame.CaptureKind, frame.Mode, frame.Day, "incomplete", 0, false, [], frame.Record.V);
                _manifests[id] = manifest;
                SaveManifest(manifest);
            }
            // One source, one wire version: the decoder rejects a capture that mixes them.
            if (manifest.Finalized || frame.Record.V != manifest.SourceVersion) { Drop(id, "invalid"); return; }
            if (path is null)
            {
                var files = ChunkFiles(id);
                index = files.Length == 0 ? 0 : int.Parse(Path.GetFileNameWithoutExtension(files[^1]), CultureInfo.InvariantCulture);
                path = ChunkPath(id, index);
                length = files.Length == 0 ? 0 : new FileInfo(path).Length;
            }
            if (length > 0 && length + bytes.Length > TargetChunkBytes)
            {
                WritePending(path);
                // A finished chunk is safe before the next one starts, so recovery never meets a hole between them.
                FlushToDevice();
                path = ChunkPath(id, ++index);
                length = 0;
            }
            // Leave room for recovery gap/end in the final chunk.
            if (index >= MaxChunks || index == MaxChunks - 1 && length > 0 && length + bytes.Length > MaxChunkBytes - MaxLineBytes)
            { Drop(id, "dropped_local"); return; }
            pending.Write(bytes);
            length += bytes.Length;
            stored += bytes.Length;
            if (frame.Record.Kind == "end")
            {
                WritePending(path);
                FlushToDevice();
                FinalizeCapture(manifest);
            }
        }
        if (pending.Length > 0) WritePending(path!);
        if (_unflushed is not null && _time.GetElapsedTime(_flushedAt) >= DeviceFlushInterval) FlushToDevice();
        SetStatus("queued");

        void WritePending(string file)
        {
            using (var stream = new FileStream(file, FileMode.Append, FileAccess.Write, FileShare.Read)) stream.Write(pending.GetBuffer(), 0, (int)pending.Length);
            pending.SetLength(0);
            if (_unflushed is null) _flushedAt = _time.GetTimestamp();
            _unflushed = file;
        }
    }

    /// <summary>
    /// Forces the open chunk's written records onto the device. Every write is in the system's cache at once, so a crash of
    /// the app loses nothing; only a power cut can take what came after the last flush. A flush per record cost the drive
    /// about 12 KB each, some 160 MB for one Battlegrounds game (docs/local-data.md).
    /// </summary>
    private void FlushToDevice()
    {
        if (_unflushed is not { } path) return;
        _unflushed = null;
        // The capture may have been dropped or withdrawn meanwhile.
        if (!File.Exists(path)) return;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.Read);
        file.Flush(flushToDisk: true);
        DeviceFlushes++;
    }
}
