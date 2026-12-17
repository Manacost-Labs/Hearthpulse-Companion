using System.Globalization;
using System.Net.Sockets;
using System.Text;

namespace Hearthpulse.Core.Replay3D;

/// <summary>One connection: requests read one after another (keep-alive), each answered with a file or a status.</summary>
public sealed partial class ReplayPlayerServer
{
    /// <summary>A request's line and headers together; a web view sends well under 2 KB.</summary>
    private const int MaxHeader = 16 * 1024;

    /// <summary>A kept-alive connection with no new request is closed after this.</summary>
    private static readonly TimeSpan Idle = TimeSpan.FromSeconds(30);

    private static readonly byte[] HeaderEnd = "\r\n\r\n"u8.ToArray();

    private async Task ServeAsync(TcpClient client, CancellationToken stop)
    {
        using (client)
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            var buffer = new byte[MaxHeader];
            var count = 0;
            while (!stop.IsCancellationRequested)
            {
                Request? request;
                try
                {
                    using var idle = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    idle.CancelAfter(Idle);
                    (request, count) = await ReadRequestAsync(stream, buffer, count, idle.Token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
                {
                    // Closed by the page, idle too long, or the app is closing.
                    return;
                }

                if (request is null)
                {
                    return;
                }

                bool keepAlive;
                try
                {
                    keepAlive = await RespondAsync(stream, request, stop).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
                {
                    // The page went away in the middle of a file (a step skipped, the window closed).
                    return;
                }

                if (!keepAlive)
                {
                    return;
                }
            }
        }
    }

    /// <summary>
    /// The next request's head, and how many bytes of the one after it are already in the buffer. Null when the
    /// connection closed between requests. A head that does not fit is answered by <see cref="Request.TooLarge"/>.
    /// </summary>
    private static async Task<(Request? Request, int Buffered)> ReadRequestAsync(Stream stream, byte[] buffer, int count, CancellationToken cancel)
    {
        while (true)
        {
            var end = buffer.AsSpan(0, count).IndexOf(HeaderEnd);
            if (end >= 0)
            {
                var head = Encoding.Latin1.GetString(buffer, 0, end);
                var used = end + HeaderEnd.Length;
                Buffer.BlockCopy(buffer, used, buffer, 0, count - used);
                return (Request.Parse(head), count - used);
            }

            if (count == buffer.Length)
            {
                return (Request.TooLarge, 0);
            }

            var read = await stream.ReadAsync(buffer.AsMemory(count), cancel).ConfigureAwait(false);
            if (read == 0)
            {
                return (null, 0);
            }

            count += read;
        }
    }

    /// <summary>Answers one request; false when the connection is to be closed after it.</summary>
    private async Task<bool> RespondAsync(Stream stream, Request request, CancellationToken stop)
    {
        if (request.Status is { } bad)
        {
            await WriteStatusAsync(stream, bad, keepAlive: false, head: false, stop).ConfigureAwait(false);
            return false;
        }

        var head = string.Equals(request.Method, "HEAD", StringComparison.Ordinal);
        var keepAlive = request.KeepAlive;

        if (!IsLoopbackHost(request.Header("Host")))
        {
            await WriteStatusAsync(stream, 403, keepAlive, head, stop).ConfigureAwait(false);
            return keepAlive;
        }

        var path = request.Target;
        var query = path.IndexOfAny(['?', '#']);
        if (query >= 0)
        {
            path = path[..query];
        }

        if ((ReplayPlayerRoutes.Resolve(path, Token, _sources) ?? await FromSiteAsync(path, stop).ConfigureAwait(false)) is not { } file)
        {
            await WriteStatusAsync(stream, 404, keepAlive, head, stop).ConfigureAwait(false);
            return keepAlive;
        }

        var (sent, encoding) = Encoded(file.Path, request.Header("Accept-Encoding"));
        var (content, failure) = Open(sent);
        if (content is null)
        {
            await WriteStatusAsync(stream, failure, keepAlive, head, stop).ConfigureAwait(false);
            return keepAlive;
        }

        await using (content.ConfigureAwait(false))
        {
            var headers = new StringBuilder();
            headers.Append("HTTP/1.1 200 OK\r\n");
            headers.Append("Content-Type: ").Append(ContentTypeOf(file.Path)).Append("\r\n");
            headers.Append("Content-Length: ").Append(content.Length.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            headers.Append("Cache-Control: ").Append(file.CacheControl).Append("\r\n");
            if (encoding is not null)
            {
                headers.Append("Content-Encoding: ").Append(encoding).Append("\r\n");
            }

            if (encoding is not null || HasEncodedSibling(file.Path))
            {
                headers.Append("Vary: Accept-Encoding\r\n");
            }

            AppendCommon(headers, keepAlive);
            await stream.WriteAsync(Encoding.Latin1.GetBytes(headers.ToString()), stop).ConfigureAwait(false);
            if (!head)
            {
                await content.CopyToAsync(stream, stop).ConfigureAwait(false);
            }
        }

        return keepAlive;
    }

    /// <summary>
    /// A pack file from the site's pack, through its disk cache, while no pack is on disk (<see cref="ReplaySitePack"/>);
    /// null for any other address, or when the site does not have it or cannot be reached.
    /// </summary>
    private async Task<ReplayPlayerFile?> FromSiteAsync(string path, CancellationToken stop)
    {
        if (_sources.Site is not { } site || ReplayPlayerRoutes.PackParts(path, Token) is not { } parts || _sources.Assets() is not null)
        {
            return null;
        }

        return await site.FileAsync(parts, stop).ConfigureAwait(false) is { } cached
            ? new ReplayPlayerFile(cached, ReplayPlayerRoutes.PackCache(parts))
            : null;
    }

    /// <summary>The file opened for an asynchronous read, or the status that answers instead (404 missing, 500 unreadable).</summary>
    private static (FileStream? Content, int Status) Open(string path)
    {
        try
        {
            return (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 64 * 1024, useAsync: true), 200);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return (null, 404);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error($"3D replay server could not read {path}", ex);
            return (null, 500);
        }
    }

    /// <summary>A precompressed sibling (<c>.br</c>, then <c>.gz</c>) when the client takes it, else the file itself.</summary>
    private static (string Path, string? Encoding) Encoded(string path, string? acceptEncoding)
    {
        if (acceptEncoding is not { Length: > 0 })
        {
            return (path, null);
        }

        if (Accepts(acceptEncoding, "br") && File.Exists(path + ".br"))
        {
            return (path + ".br", "br");
        }

        return Accepts(acceptEncoding, "gzip") && File.Exists(path + ".gz") ? (path + ".gz", "gzip") : (path, null);
    }

    private static bool HasEncodedSibling(string path) => File.Exists(path + ".br") || File.Exists(path + ".gz");

    /// <summary>Whether an Accept-Encoding list names the coding without <c>q=0</c>.</summary>
    internal static bool Accepts(string acceptEncoding, string coding)
    {
        foreach (var item in acceptEncoding.Split(','))
        {
            var parts = item.Split(';', StringSplitOptions.TrimEntries);
            if (!string.Equals(parts[0], coding, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return !parts.Skip(1).Any(p => p.Replace(" ", string.Empty, StringComparison.Ordinal) is "q=0" or "q=0.0" or "q=0.00" or "q=0.000");
        }

        return false;
    }

    /// <summary>The Host header must be the loopback with this server's port (a page of a DNS name pointed here is not).</summary>
    private bool IsLoopbackHost(string? host) =>
        host is not null
        && (string.Equals(host, string.Create(CultureInfo.InvariantCulture, $"127.0.0.1:{Port}"), StringComparison.Ordinal)
            || string.Equals(host, string.Create(CultureInfo.InvariantCulture, $"localhost:{Port}"), StringComparison.OrdinalIgnoreCase));

    private static async Task WriteStatusAsync(Stream stream, int status, bool keepAlive, bool head, CancellationToken stop)
    {
        var body = Encoding.ASCII.GetBytes(ReasonOf(status));
        var headers = new StringBuilder();
        headers.Append(CultureInfo.InvariantCulture, $"HTTP/1.1 {status} {ReasonOf(status)}\r\n");
        headers.Append("Content-Type: text/plain; charset=utf-8\r\n");
        headers.Append(CultureInfo.InvariantCulture, $"Content-Length: {body.Length}\r\n");
        headers.Append("Cache-Control: no-store\r\n");
        if (status == 405)
        {
            headers.Append("Allow: GET, HEAD\r\n");
        }

        AppendCommon(headers, keepAlive);
        await stream.WriteAsync(Encoding.Latin1.GetBytes(headers.ToString()), stop).ConfigureAwait(false);
        if (!head)
        {
            await stream.WriteAsync(body, stop).ConfigureAwait(false);
        }
    }

    private static void AppendCommon(StringBuilder headers, bool keepAlive)
    {
        headers.Append("X-Content-Type-Options: nosniff\r\n");
        headers.Append("Referrer-Policy: no-referrer\r\n");
        headers.Append(keepAlive ? "Connection: keep-alive\r\n" : "Connection: close\r\n");
        headers.Append("\r\n");
    }

    private static string ReasonOf(int status) => status switch
    {
        400 => "Bad Request",
        403 => "Forbidden",
        404 => "Not Found",
        405 => "Method Not Allowed",
        431 => "Request Header Fields Too Large",
        _ => "Internal Server Error",
    };

    /// <summary>The Content-Type of a file by its extension; the player's worker is a module script, so JS is text/javascript.</summary>
    internal static string ContentTypeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".html" or ".htm" => "text/html; charset=utf-8",
        ".js" or ".mjs" => "text/javascript; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".json" or ".map" => "application/json; charset=utf-8",
        ".txt" => "text/plain; charset=utf-8",
        ".webp" => "image/webp",
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".svg" => "image/svg+xml",
        ".ico" => "image/x-icon",
        ".woff2" => "font/woff2",
        ".woff" => "font/woff",
        ".ttf" => "font/ttf",
        ".wasm" => "application/wasm",
        ".ktx2" => "image/ktx2",
        _ => "application/octet-stream",
    };

    /// <summary>A request's head: the request line and the headers (a body is not taken: GET and HEAD have none).</summary>
    private sealed class Request
    {
        private readonly Dictionary<string, string> _headers = new(StringComparer.OrdinalIgnoreCase);

        public static Request TooLarge { get; } = new() { Status = 431 };

        public string Method { get; private init; } = string.Empty;

        public string Target { get; private init; } = string.Empty;

        /// <summary>Set when the request is answered by this status and the connection closed.</summary>
        public int? Status { get; private init; }

        public bool KeepAlive { get; private set; }

        public string? Header(string name) => _headers.GetValueOrDefault(name);

        public static Request Parse(string head)
        {
            var lines = head.Split("\r\n");
            var first = lines[0].Split(' ');
            if (first.Length != 3 || !first[1].StartsWith('/') || first[2] is not ("HTTP/1.1" or "HTTP/1.0"))
            {
                return new Request { Status = 400 };
            }

            if (first[0] is not ("GET" or "HEAD"))
            {
                return new Request { Status = 405 };
            }

            var request = new Request { Method = first[0], Target = first[1] };
            foreach (var line in lines.Skip(1))
            {
                var colon = line.IndexOf(':', StringComparison.Ordinal);
                if (colon <= 0)
                {
                    return new Request { Status = 400 };
                }

                request._headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
            }

            // A body would be read as the next request: none is taken, so a request that has one closes the connection.
            if (request.Header("Transfer-Encoding") is not null
                || (request.Header("Content-Length") is { } length && !string.Equals(length, "0", StringComparison.Ordinal)))
            {
                return new Request { Status = 400 };
            }

            var connection = request.Header("Connection") ?? string.Empty;
            request.KeepAlive = string.Equals(first[2], "HTTP/1.1", StringComparison.Ordinal)
                ? !connection.Contains("close", StringComparison.OrdinalIgnoreCase)
                : connection.Contains("keep-alive", StringComparison.OrdinalIgnoreCase);
            return request;
        }
    }
}
