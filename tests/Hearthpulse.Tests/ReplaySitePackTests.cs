using System.Net;
using System.Security.Cryptography;
using System.Text;
using Hearthpulse.Core.Replay3D;

namespace Hearthpulse.Tests;

/// <summary>
/// The site's asset pack through the app's cache (<c>docs/replay-3d.md</c>, "The site's pack"): current.json, the
/// manifest's SHA-256, only hearthpulse.net, the least recently used files out first, the quiet time after a failure,
/// and the local server serving it while no pack is on disk.
/// </summary>
public sealed class ReplaySitePackTests : IDisposable
{
    private const string Build = "37.2.2.260747";
    private readonly string _root = TestDataFolder.Scratch("hp-site-pack");
    private readonly FakeSite _site = new();
    private readonly HttpClient _http;
    private DateTime _now = new(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

    public ReplaySitePackTests()
    {
        _http = new HttpClient(_site);
        _site.Files["current.json"] = Encoding.UTF8.GetBytes("{\"build\":\"" + Build + "\"}");
    }

    public void Dispose()
    {
        _http.Dispose();
        TestDataFolder.TryDelete(_root);
    }

    private ReplaySitePack Pack(long limit = ReplaySitePack.DefaultLimit) => new(_http, Path.Combine(_root, "cache"), limit, () => _now);

    [Fact]
    public async Task The_site_names_its_build_and_current_json_is_served_from_the_cache()
    {
        var pack = Pack();
        Assert.True(await pack.IsReachableAsync(fresh: false));
        var index = await pack.FileAsync([ReplayPlayerFolders.PackIndex], CancellationToken.None);
        Assert.NotNull(index);
        Assert.Contains(Build, await File.ReadAllTextAsync(index), StringComparison.Ordinal);
        Assert.Equal(Path.Combine(pack.Root, ReplayPlayerFolders.PackIndex), index);

        // A known build is trusted for a few minutes, then asked again.
        Assert.True(await pack.IsReachableAsync(fresh: false));
        Assert.Single(_site.Asked);
        _now = _now.AddMinutes(6);
        Assert.True(await pack.IsReachableAsync(fresh: false));
        Assert.Equal(2, _site.Asked.Count);
    }

    [Theory]
    [InlineData("{\"build\":\"../secret\"}")]
    [InlineData("{\"build\":\"latest.\"}")]
    [InlineData("{\"build\":\"-x\"}")]
    [InlineData("{\"build\":\"a/b\"}")]
    [InlineData("{\"build\":37}")]
    [InlineData("[]")]
    [InlineData("not json")]
    public async Task A_current_json_without_a_build_name_is_not_a_pack(string body)
    {
        _site.Files["current.json"] = Encoding.UTF8.GetBytes(body);
        Assert.False(await Pack().IsReachableAsync(fresh: true));
    }

    [Fact]
    public async Task An_unreachable_site_is_asked_again_after_half_a_minute_or_on_retry()
    {
        _site.Offline = true;
        var pack = Pack();
        Assert.False(await pack.IsReachableAsync(fresh: false));
        Assert.False(await pack.IsReachableAsync(fresh: false));
        Assert.Null(await pack.FileAsync([ReplayPlayerFolders.PackIndex], CancellationToken.None));
        Assert.Single(_site.Asked);

        // "Retry" asks at once; so does the next request after the quiet time.
        Assert.False(await pack.IsReachableAsync(fresh: true));
        Assert.Equal(2, _site.Asked.Count);
        _now = _now.AddSeconds(31);
        Assert.False(await pack.IsReachableAsync(fresh: false));
        Assert.Equal(3, _site.Asked.Count);

        _site.Offline = false;
        Assert.True(await pack.IsReachableAsync(fresh: true));
    }

    [Fact]
    public async Task A_file_is_kept_only_when_it_matches_the_manifest()
    {
        var good = Encoding.UTF8.GetBytes("the card's picture");
        _site.Files[Build + "/manifest.json"] = Encoding.UTF8.GetBytes(
            "{\"files\":[{\"file\":\"cards/a.webp\",\"sha256\":\"" + Convert.ToHexStringLower(SHA256.HashData(good)) + "\"}]}");
        _site.Files[Build + "/cards/a.webp"] = Encoding.UTF8.GetBytes("something else");
        _site.Files[Build + "/scene/board.bin"] = Encoding.UTF8.GetBytes("not in the manifest");
        var pack = Pack();

        Assert.Null(await pack.FileAsync([Build, "cards", "a.webp"], CancellationToken.None));
        Assert.False(File.Exists(Path.Combine(pack.Root, Build, "cards", "a.webp")));

        _site.Files[Build + "/cards/a.webp"] = good;
        var path = await pack.FileAsync([Build, "cards", "a.webp"], CancellationToken.None);
        Assert.Equal(good, await File.ReadAllBytesAsync(path!));

        // A file the manifest does not list is taken as it comes; a cached one is not asked again.
        Assert.NotNull(await pack.FileAsync([Build, "scene", "board.bin"], CancellationToken.None));
        var asked = _site.Asked.Count;
        Assert.Equal(path, await pack.FileAsync([Build, "cards", "a.webp"], CancellationToken.None));
        Assert.Equal(asked, _site.Asked.Count);

        // Nothing outside a build's folder, nor the cache's own files.
        Assert.Null(await pack.FileAsync([Build], CancellationToken.None));
        Assert.Null(await pack.FileAsync(["latest", "a.webp"], CancellationToken.None));
        Assert.Null(await pack.FileAsync([Build, ".tmp", "a"], CancellationToken.None));
        Assert.Null(await pack.FileAsync([Build, "missing.bin"], CancellationToken.None));
    }

    [Fact]
    public async Task A_redirect_off_the_site_is_not_followed_into_the_cache()
    {
        _site.AnsweredFrom = new Uri("https://example.org/replay-assets/current.json");
        Assert.False(await Pack().IsReachableAsync(fresh: true));

        _site.AnsweredFrom = new Uri("http://hearthpulse.net/replay-assets/current.json");
        Assert.False(await Pack().IsReachableAsync(fresh: true));

        Assert.True(ReplaySitePack.IsSite(new Uri("https://HEARTHPULSE.net/replay-assets/x")));
        Assert.False(ReplaySitePack.IsSite(new Uri("https://hearthpulse.net:8443/replay-assets/x")));
        Assert.False(ReplaySitePack.IsSite(null));
    }

    [Fact]
    public async Task Past_its_limit_the_cache_drops_the_least_recently_used_files()
    {
        _site.Files[Build + "/manifest.json"] = "{}"u8.ToArray();
        foreach (var name in new[] { "a", "b", "c" })
        {
            _site.Files[Build + "/" + name + ".bin"] = new byte[70];
        }

        // current.json (25 bytes) is in the cache too, and never goes.
        var pack = Pack(limit: 230);
        Assert.True(await pack.IsReachableAsync(fresh: true));
        var a = await pack.FileAsync([Build, "a.bin"], CancellationToken.None);
        var b = await pack.FileAsync([Build, "b.bin"], CancellationToken.None);

        // "a" read again later than "b" was fetched; "c" takes the cache past 230 bytes.
        _now = DateTime.UtcNow.AddHours(1);
        Assert.Equal(a, await pack.FileAsync([Build, "a.bin"], CancellationToken.None));
        var c = await pack.FileAsync([Build, "c.bin"], CancellationToken.None);

        Assert.True(File.Exists(a));
        Assert.False(File.Exists(b));
        Assert.True(File.Exists(c));
        Assert.True(File.Exists(Path.Combine(pack.Root, ReplayPlayerFolders.PackIndex)));
    }

    [Fact]
    public async Task Past_its_limit_the_cache_keeps_the_packs_index_files()
    {
        // The manifest is as large as a card and the oldest file of all: the limit still never takes it.
        _site.Files[Build + "/manifest.json"] = Encoding.UTF8.GetBytes("{\"files\":[]}" + new string(' ', 58));
        foreach (var name in new[] { "a", "b" })
        {
            _site.Files[Build + "/" + name + ".bin"] = new byte[70];
        }

        var pack = Pack(limit: 230);
        Assert.True(await pack.IsReachableAsync(fresh: true));
        var a = await pack.FileAsync([Build, "a.bin"], CancellationToken.None);
        Assert.NotNull(a);
        var manifest = Path.Combine(pack.Root, Build, "manifest.json");
        var list = Path.Combine(pack.Root, Build, "files.json");
        var index = Path.Combine(pack.Root, ReplayPlayerFolders.PackIndex);
        Assert.True(File.Exists(manifest));
        await File.WriteAllTextAsync(list, "{\"core\":[]}" + new string(' ', 49));
        var old = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (var path in new[] { manifest, list, index })
        {
            File.SetLastAccessTimeUtc(path, old);
        }

        // "b" takes the cache past 230 bytes: a card goes, the index files stay.
        Assert.NotNull(await pack.FileAsync([Build, "b.bin"], CancellationToken.None));
        Assert.False(File.Exists(a));
        Assert.True(File.Exists(manifest));
        Assert.True(File.Exists(list));
        Assert.True(File.Exists(index));

        // The build's files are still read through its manifest: no second fetch of it.
        var asked = _site.Asked.Count(p => p.EndsWith("manifest.json", StringComparison.Ordinal));
        Assert.NotNull(await pack.FileAsync([Build, "a.bin"], CancellationToken.None));
        Assert.Equal(asked, _site.Asked.Count(p => p.EndsWith("manifest.json", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_site_without_its_pack_yet_is_told_apart_from_one_out_of_reach()
    {
        _site.Files.Remove("current.json");
        var pack = Pack();
        Assert.False(await pack.IsReachableAsync(fresh: true));
        Assert.True(pack.NotPublished);
        Assert.Null(await pack.FileAsync([ReplayPlayerFolders.PackIndex], CancellationToken.None));

        _site.Offline = true;
        Assert.False(await pack.IsReachableAsync(fresh: true));
        Assert.False(pack.NotPublished);

        _site.Offline = false;
        _site.Files["current.json"] = Encoding.UTF8.GetBytes("{\"build\":\"" + Build + "\"}");
        Assert.True(await pack.IsReachableAsync(fresh: true));
        Assert.False(pack.NotPublished);
    }

    [Fact]
    public void The_server_asks_the_site_only_for_the_pack_folder()
    {
        Assert.Equal(["1.2", "cards", "a.webp"], ReplayPlayerRoutes.PackParts("/tok/replay-assets/1.2/cards/a.webp", "tok")!);
        Assert.Equal([ReplayPlayerFolders.PackIndex], ReplayPlayerRoutes.PackParts("/tok/replay-assets/current.json", "tok")!);
        Assert.Null(ReplayPlayerRoutes.PackParts("/tok/replay-assets", "tok"));
        Assert.Null(ReplayPlayerRoutes.PackParts("/other/replay-assets/1.2/a.bin", "tok"));
        Assert.Null(ReplayPlayerRoutes.PackParts("/tok/assets/app.js", "tok"));
        Assert.Null(ReplayPlayerRoutes.PackParts("/tok/replay-assets/%2e%2e/secret", "tok"));
        Assert.Equal("no-cache", ReplayPlayerRoutes.PackCache([ReplayPlayerFolders.PackIndex]));
        Assert.Equal("max-age=86400", ReplayPlayerRoutes.PackCache(["1.2", "a.bin"]));
    }

    [Fact]
    public async Task The_local_server_serves_the_sites_pack_while_no_pack_is_on_disk()
    {
        var player = Directory.CreateDirectory(Path.Combine(_root, "player")).FullName;
        await File.WriteAllTextAsync(Path.Combine(player, ReplayPlayerFolders.PlayerPage), "<!doctype html>");
        _site.Files[Build + "/manifest.json"] = "{}"u8.ToArray();
        _site.Files[Build + "/scene/board.bin"] = "board"u8.ToArray();
        string? assets = null;
        var pack = Pack();
        using var server = new ReplayPlayerServer(new ReplayPlayerSources(() => player, () => assets, Path.Combine(_root, "recent"), Path.Combine(_root, "saved"), pack));
        using var http = new HttpClient();

        Assert.Equal(ReplayPlayerState.NoAssets, server.State);
        Assert.True(server.UsesSitePack);
        Assert.Equal(pack.Root, server.SiteCache);
        Assert.True(await server.SiteReachableAsync(fresh: true));
        var root = server.BaseAddress();
        Assert.Contains(Build, await http.GetStringAsync(root + "replay-assets/current.json"), StringComparison.Ordinal);
        Assert.Equal("board", await http.GetStringAsync(root + "replay-assets/" + Build + "/scene/board.bin"));
        using (var missing = await http.GetAsync(root + "replay-assets/" + Build + "/missing.bin"))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        // A pack on disk wins: the site is not asked for what it lacks.
        assets = Directory.CreateDirectory(Path.Combine(_root, "local")).FullName;
        await File.WriteAllTextAsync(Path.Combine(assets, ReplayPlayerFolders.PackIndex), "{\"build\":\"9.9\"}");
        Assert.False(server.UsesSitePack);
        var asked = _site.Asked.Count;
        using (var local = await http.GetAsync(root + "replay-assets/" + Build + "/scene/other.bin"))
        {
            Assert.Equal(HttpStatusCode.NotFound, local.StatusCode);
        }

        Assert.Equal(asked, _site.Asked.Count);

        // Without the site's pack the server serves only a pack on disk.
        using var plain = new ReplayPlayerServer(new ReplayPlayerSources(() => player, () => null, _root, _root));
        Assert.False(plain.UsesSitePack);
        Assert.Null(plain.SiteCache);
        Assert.False(await plain.SiteReachableAsync(fresh: true));
    }

    /// <summary>hearthpulse.net's pack folder in memory: the files by their path under it, every request noted.</summary>
    internal sealed class FakeSite : HttpMessageHandler
    {
        public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

        public List<string> Asked { get; } = [];

        public bool Offline { get; set; }

        /// <summary>The address the answer came from after redirects; null: the one asked.</summary>
        public Uri? AnsweredFrom { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath["/replay-assets/".Length..]);
            lock (Asked)
            {
                Asked.Add(path);
            }

            if (Offline)
            {
                throw new HttpRequestException("offline");
            }

            var response = Files.TryGetValue(path, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound);
            response.RequestMessage = AnsweredFrom is null ? request : new HttpRequestMessage(HttpMethod.Get, AnsweredFrom);
            return Task.FromResult(response);
        }
    }
}
