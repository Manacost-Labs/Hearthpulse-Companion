using System.IO.Compression;
using System.Text.Json;

namespace Hearthpulse.Core;

/// <summary>
/// Files of the cache folder: downloaded answers, packed on disk (JSON shrinks to about a tenth) and written only when the
/// content changed. Plain files of earlier versions are read as they are. Written through a temporary file beside the
/// target, so a reader never meets half an answer and a crash leaves the old one.
/// </summary>
internal static class PackedCache
{
    /// <summary>Smaller content is stored plain: a file takes a whole 4 KB cluster anyway.</summary>
    private const int SmallestPacked = 4096;

    /// <summary>
    /// Opens a cache file, unpacked when it is packed. Beside another load that is moving its answer into place: the move's
    /// handle asks for delete access, and a reader that does not share it (<see cref="File.ReadAllBytes(string)"/>) is refused.
    /// </summary>
    public static Stream Open(string path)
    {
        var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            var packed = file.ReadByte() == 0x1F && file.ReadByte() == 0x8B;
            file.Position = 0;
            return packed ? new PackedStream(file) : file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    /// <summary>The whole content of a cache file, unpacked.</summary>
    /// <exception cref="JsonException">The packed file is damaged, or holds more than <paramref name="maxBytes"/>.</exception>
    public static byte[] ReadAllBytes(string path, long maxBytes = long.MaxValue)
    {
        using var stream = Open(path);
        using var bytes = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = stream.Read(buffer)) > 0)
        {
            if (bytes.Length + read > maxBytes)
            {
                throw new JsonException("The packed file holds more than it may.");
            }

            bytes.Write(buffer, 0, read);
        }

        return bytes.ToArray();
    }

    /// <summary>
    /// The file a cache of <paramref name="name"/> is read from: <c>name.gz</c>, or the plain <c>name</c> an earlier
    /// version left. The packed copy has a name of its own where an earlier version, put back by the player, would not
    /// ask for a fresh one but show nothing.
    /// </summary>
    public static string Named(string name) => File.Exists(name) && !File.Exists(name + ".gz") ? name : name + ".gz";

    /// <summary>Writes the packed copy of <paramref name="name"/> (see <see cref="Named"/>) and removes the plain one; returns its path.</summary>
    public static Task<string> ReplaceAsync(string name, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        ReplaceStoredAsync(name, Pack(content), cancellationToken);

    /// <summary>Like ReplaceAsync, with the content already packed while downloading it.</summary>
    public static async Task<string> ReplaceStoredAsync(string name, ReadOnlyMemory<byte> stored, CancellationToken cancellationToken)
    {
        var path = name + ".gz";
        await WriteStoredAsync(path, stored, cancellationToken).ConfigureAwait(false);
        TryDelete(name);
        return path;
    }

    /// <summary>
    /// Writes <paramref name="content"/>, or only renews the file's age when it holds the same already. Throws what the file
    /// system throws, with nothing left behind.
    /// </summary>
    public static Task WriteAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) =>
        WriteStoredAsync(path, Pack(content), cancellationToken);

    private static async Task WriteStoredAsync(string path, ReadOnlyMemory<byte> stored, CancellationToken cancellationToken)
    {
        if (TryRenew(path, stored.Span))
        {
            return;
        }

        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(temp, stored, cancellationToken).ConfigureAwait(false);
            await MoveWithRetryAsync(temp, path, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // A cancelled or failed write leaves no half-written temporary file behind (after the move there is none).
            TryDelete(temp);
        }
    }

    private static ReadOnlyMemory<byte> Pack(ReadOnlyMemory<byte> content)
    {
        if (content.Length < SmallestPacked)
        {
            return content;
        }

        var packed = new MemoryStream(content.Length / 8);
        using (var gzip = new GZipStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(content.Span);
        }

        return packed.GetBuffer().AsMemory(0, (int)packed.Length);
    }

    /// <summary>True when the file holds exactly these bytes: it counts as fresh again without being written.</summary>
    private static bool TryRenew(string path, ReadOnlySpan<byte> stored)
    {
        try
        {
            var file = new FileInfo(path);
            if (!file.Exists || file.Length != stored.Length || !stored.SequenceEqual(File.ReadAllBytes(path)))
            {
                return false;
            }

            File.SetLastWriteTimeUtc(path, DateTime.UtcNow);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Held by another program: written the usual way, which waits for it.
            return false;
        }
    }

    /// <summary>
    /// On Windows a reader of the old copy, an antivirus scanner or the search indexer can hold the file for a moment
    /// (seen in a log: UnauthorizedAccessException on the move); a short retry keeps the fresh answer.
    /// </summary>
    private static async Task MoveWithRetryAsync(string temp, string file, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temp, file, overwrite: true);
                return;
            }
            catch (Exception ex) when (attempt < 4 && ex is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(25 << attempt, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Unpacks; a damaged file is unreadable JSON to its reader, as a damaged plain one is.</summary>
    private sealed class PackedStream(Stream file) : Stream
    {
        private readonly GZipStream _unpacked = new(file, CompressionMode.Decompress);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        public override int Read(Span<byte> buffer)
        {
            try
            {
                return _unpacked.Read(buffer);
            }
            catch (InvalidDataException ex)
            {
                throw Damaged(ex);
            }
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            try
            {
                return await _unpacked.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidDataException ex)
            {
                throw Damaged(ex);
            }
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _unpacked.Dispose();
            }

            base.Dispose(disposing);
        }

        private static JsonException Damaged(InvalidDataException ex) => new("The packed cache file is damaged.", ex);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
