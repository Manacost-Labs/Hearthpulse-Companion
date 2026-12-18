using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Hearthpulse.Core.Replay;

namespace Hearthpulse.Core.Replay3D;

/// <summary>Whether the 3D replay can play: its page and its pack are both there.</summary>
public enum ReplayPlayerState
{
    Ready,

    /// <summary>The app was built without the player's page (<c>replay-player</c> next to it).</summary>
    NoPlayer,

    /// <summary>No asset pack: it is built from the player's Hearthstone files, see <c>docs/replay-3d.md</c>.</summary>
    NoAssets,
}

/// <summary>
/// The 3D replay's local web server (<c>docs/replay-3d.md</c>): serves the player's page, the asset pack and the replay
/// files to the app's web view and to the system browser. Listens on 127.0.0.1 only, on a free port, from the first
/// address asked for; every address starts with a random token, so another page in the browser cannot guess it, and the
/// Host header must name the loopback, so a DNS name pointed at 127.0.0.1 is refused. GET and HEAD only.
/// </summary>
/// <remarks>
/// A small HTTP/1.1 server on a socket rather than <see cref="HttpListener"/>: on Windows that one goes through
/// http.sys, which wants a URL reservation for anything but localhost and can be blocked by policy; a loopback socket
/// works the same on every system the app runs on.
/// </remarks>
public sealed partial class ReplayPlayerServer : IDisposable
{
    private readonly ReplayPlayerSources _sources;
    private readonly Lock _gate = new();
    private readonly CancellationTokenSource _stop = new();
    private TcpListener? _listener;
    private bool _disposed;

    public ReplayPlayerServer(ReplayPlayerSources sources)
    {
        _sources = sources;
        Token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
    }

    /// <summary>
    /// The server for this app: the player next to it, a pack of the player's own when there is one (the setting, then
    /// <c>HP_ASSETS_DIR</c>, then <c>&lt;data&gt;\replay-assets</c>; read on every request), else the site's pack through
    /// <c>&lt;data&gt;\replay-cache</c> when a client is given.
    /// </summary>
    public static ReplayPlayerServer ForApp(Func<string?> chosenAssets, HttpClient? http = null) => new(new ReplayPlayerSources(
        ReplayPlayerFolders.FindPlayer,
        () => ReplayPlayerFolders.FindAssets(chosenAssets()),
        AppPaths.Replays,
        AppPaths.SavedReplays,
        http is null ? null : ReplaySitePack.ForApp(http)));

    /// <summary>The first path segment of every address.</summary>
    internal string Token { get; }

    /// <summary>The port, 0 until the first address was asked for.</summary>
    internal int Port { get; private set; }

    /// <summary>Whether the page and the pack are there now (both are looked for again on every call).</summary>
    public ReplayPlayerState State =>
        _sources.Player() is null ? ReplayPlayerState.NoPlayer
        : _sources.Assets() is null ? ReplayPlayerState.NoAssets
        : ReplayPlayerState.Ready;

    /// <summary>Whether the page reads the site's pack: no pack is on disk and the server may ask the site.</summary>
    public bool UsesSitePack => _sources.Site is not null && _sources.Assets() is null;

    /// <summary>The site pack's cache folder, or null when the server serves only a pack on disk.</summary>
    public string? SiteCache => _sources.Site?.Root;

    /// <summary>The site's pack (its download ahead, its cache), or null when the server serves only a pack on disk.</summary>
    public ReplaySitePack? Site => _sources.Site;

    /// <summary>
    /// Whether the site's pack answers, to stand in for a missing one on disk (<see cref="ReplayPlayerState.NoAssets"/>
    /// becomes ready). After a failure the site is asked again only after half a minute, unless <paramref name="fresh"/>
    /// (the "Retry" button). False at once without the site's pack.
    /// </summary>
    public Task<bool> SiteReachableAsync(bool fresh, CancellationToken cancel = default) =>
        _sources.Site is { } site ? site.IsReachableAsync(fresh, cancel) : Task.FromResult(false);

    /// <summary>The site answered that it has no pack yet (current.json: 404): the board comes later, the connection is fine.</summary>
    public bool SiteNotPublished => _sources.Site?.NotPublished == true;

    /// <summary>Whether a replay of this shelf can be played: Recent and Saved; an imported file is not served.</summary>
    public static bool Serves(ReplayShelf shelf, string? fileName) =>
        ReplayPlayerRoutes.PrefixOf(shelf) is not null && fileName is { } name && ReplayPlayerRoutes.IsReplayName(name);

    /// <summary>
    /// The shelf a replay is on now, or null when it is on neither: a History game's file trimmed from Recent may still
    /// be in Saved (starred), as <see cref="ReplayLibrary.Load"/> finds it. Reads the disk.
    /// </summary>
    public ReplayShelf? Locate(ReplayShelf shelf, string fileName)
    {
        if (!Serves(shelf, fileName))
        {
            return null;
        }

        if (File.Exists(Path.Combine(shelf == ReplayShelf.Recent ? _sources.Recent : _sources.Saved, fileName)))
        {
            return shelf;
        }

        return shelf == ReplayShelf.Recent && File.Exists(Path.Combine(_sources.Saved, fileName)) ? ReplayShelf.Saved : null;
    }

    /// <summary>
    /// The page playing a replay, opened at a step (from 0): starts the server on the first call.
    /// <c>http://127.0.0.1:&lt;port&gt;/&lt;token&gt;/app.html?src=replays/&lt;file&gt;&amp;lang=ru&amp;step=12</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The shelf is not served or the name is not a plain <c>.hpr</c> file name
    /// (<see cref="Serves"/>).</exception>
    public Uri UrlFor(ReplayShelf shelf, string fileName, string language, int step)
    {
        if (!Serves(shelf, fileName))
        {
            throw new ArgumentException($"Not a replay the 3D player serves: {shelf}/{fileName}", nameof(fileName));
        }

        // The value is a relative address: the name is escaped as a path segment, then the whole as a query value.
        var src = ReplayPlayerRoutes.PrefixOf(shelf) + "/" + Uri.EscapeDataString(fileName);
        var lang = string.Equals(language, "en", StringComparison.Ordinal) ? "en" : "ru";
        var query = string.Create(CultureInfo.InvariantCulture, $"src={Uri.EscapeDataString(src)}&lang={lang}");
        if (step > 0)
        {
            query += string.Create(CultureInfo.InvariantCulture, $"&step={step}");
        }

        return new Uri(string.Create(CultureInfo.InvariantCulture, $"{BaseAddress()}{ReplayPlayerFolders.PlayerPage}?{query}"));
    }

    /// <summary><c>http://127.0.0.1:&lt;port&gt;/&lt;token&gt;/</c>; starts the server on the first call.</summary>
    internal string BaseAddress()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_listener is null)
            {
                var listener = new TcpListener(IPAddress.Loopback, 0);
                listener.Start();
                _listener = listener;
                Port = ((IPEndPoint)listener.LocalEndpoint).Port;
                AcceptAsync(listener, _stop.Token).Forget("3D replay server");
                Diag.Info(string.Create(CultureInfo.InvariantCulture, $"3D replay server on 127.0.0.1:{Port}"));
            }

            return string.Create(CultureInfo.InvariantCulture, $"http://127.0.0.1:{Port}/{Token}/");
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _stop.Cancel();
            _listener?.Dispose();
            _listener = null;
        }

        _stop.Dispose();
    }

    private async Task AcceptAsync(TcpListener listener, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stop).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException
                                           || (ex is SocketException && stop.IsCancellationRequested))
            {
                return;
            }

            ServeAsync(client, stop).Forget("3D replay request");
        }
    }
}
