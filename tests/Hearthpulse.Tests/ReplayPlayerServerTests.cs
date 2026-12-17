using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Replay3D;

namespace Hearthpulse.Tests;

/// <summary>The 3D replay's local server (<c>docs/replay-3d.md</c>): its addresses, the token, and what it refuses.</summary>
public sealed class ReplayPlayerServerTests : IDisposable
{
    private readonly string _root = TestDataFolder.Scratch("hp-replay3d");
    private readonly string _player;
    private readonly string _pack;
    private readonly string _recent;
    private readonly string _saved;
    private readonly HttpClient _http = new(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.None });

    public ReplayPlayerServerTests()
    {
        _player = Write("player/app.html", "<!doctype html><title>player</title>");
        Write("player/assets/app-1.js", "export {};");
        Write("player/assets/app-1.css", "body{}");
        Write("player/ui/logo.svg", "<svg/>");
        _pack = Path.GetDirectoryName(Write("pack/current.json", "{\"build\":\"b1\"}"))!;
        Write("pack/b1/manifest.json", "{}");
        Write("pack/b1/scene/mesh/board.bin", "mesh");
        Write("pack/b1/card.webp", "webp");
        Write("pack/.cache/secret.json", "{}");
        Write("pack/b1/cards.json", "{\"plain\":true}");
        Write("pack/b1/cards.json.br", "brotli");
        Write("pack/b1/cards.json.gz", "gzipped");
        _recent = Path.GetDirectoryName(Write("recent/game one.hpr", "recent"))!;
        _saved = Path.GetDirectoryName(Write("saved/kept.hpr", "saved"))!;
        Write("secret.txt", "outside");
        _player = Path.GetDirectoryName(_player)!;
    }

    public void Dispose()
    {
        _http.Dispose();
        TestDataFolder.TryDelete(_root);
    }

    [Fact]
    public async Task The_page_its_scripts_the_pack_and_both_shelves_are_served()
    {
        using var server = Server();
        var url = server.UrlFor(ReplayShelf.Recent, "game one.hpr", "en", 12);
        Assert.Equal("127.0.0.1", url.Host);
        Assert.Equal($"/{server.Token}/app.html", url.AbsolutePath);
        Assert.Equal("?src=replays%2Fgame%2520one.hpr&lang=en&step=12", url.Query);

        var page = await _http.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("text/html", page.Content.Headers.ContentType!.MediaType);
        Assert.True(page.Headers.CacheControl!.NoCache);

        var root = server.BaseAddress();
        Assert.Equal("<!doctype html><title>player</title>", await _http.GetStringAsync(root));
        Assert.Equal("export {};", await _http.GetStringAsync(root + "assets/app-1.js"));
        Assert.Equal("<svg/>", await _http.GetStringAsync(root + "ui/logo.svg"));
        Assert.Equal("mesh", await _http.GetStringAsync(root + "replay-assets/b1/scene/mesh/board.bin"));
        Assert.Equal("recent", await _http.GetStringAsync(root + "replays/game%20one.hpr"));
        Assert.Equal("saved", await _http.GetStringAsync(root + "saved/kept.hpr"));
        Assert.Equal("?src=saved%2Fkept.hpr&lang=ru", server.UrlFor(ReplayShelf.Saved, "kept.hpr", "ru", 0).Query);
    }

    [Theory]
    [InlineData("app.html", "text/html; charset=utf-8")]
    [InlineData("assets/app-1.js", "text/javascript; charset=utf-8")]
    [InlineData("assets/app-1.css", "text/css; charset=utf-8")]
    [InlineData("ui/logo.svg", "image/svg+xml")]
    [InlineData("replay-assets/current.json", "application/json; charset=utf-8")]
    [InlineData("replay-assets/b1/card.webp", "image/webp")]
    [InlineData("replay-assets/b1/scene/mesh/board.bin", "application/octet-stream")]
    [InlineData("replays/game%20one.hpr", "application/octet-stream")]
    public async Task Every_file_has_its_content_type_and_nosniff(string path, string type)
    {
        using var server = Server();
        using var answer = await _http.GetAsync(server.BaseAddress() + path);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(type, answer.Content.Headers.ContentType!.ToString());
        Assert.Equal("nosniff", string.Join(",", answer.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task The_pack_index_is_never_cached_and_its_other_files_are()
    {
        using var server = Server();
        using var index = await _http.GetAsync(server.BaseAddress() + "replay-assets/current.json");
        using var manifest = await _http.GetAsync(server.BaseAddress() + "replay-assets/b1/manifest.json");
        Assert.True(index.Headers.CacheControl!.NoCache);
        Assert.False(manifest.Headers.CacheControl!.NoCache);
        Assert.NotNull(manifest.Headers.CacheControl.MaxAge);
    }

    [Theory]
    [InlineData("/app.html")]
    [InlineData("/0000/app.html")]
    [InlineData("/assets/app-1.js")]
    public async Task Nothing_is_served_without_the_token(string path)
    {
        using var server = Server();
        var root = new Uri(server.BaseAddress());
        using var answer = await _http.GetAsync(new Uri(root, path));
        Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
    }

    [Theory]
    [InlineData("replay-assets/../secret.txt")]
    [InlineData("replay-assets/%2e%2e/secret.txt")]
    [InlineData("replay-assets/%2E%2E%2Fsecret.txt")]
    [InlineData("replay-assets/b1/..%5C..%5Csecret.txt")]
    [InlineData("replay-assets/./current.json")]
    [InlineData("replay-assets/.cache/secret.json")]
    [InlineData("replay-assets//current.json")]
    [InlineData("replay-assets/C:%5Csecret.txt")]
    [InlineData("replay-assets/current.json.")]
    [InlineData("replays/../saved/kept.hpr")]
    [InlineData("replays/sub/game.hpr")]
    [InlineData("replays/secret.txt")]
    [InlineData("assets/../../secret.txt")]
    [InlineData("app.html/../../secret.txt")]
    public async Task A_path_out_of_its_folder_is_refused(string path)
    {
        using var server = Server();
        server.BaseAddress();
        var answer = await RawAsync(server, $"GET /{server.Token}/{path} HTTP/1.1\r\nHost: 127.0.0.1:{server.Port}\r\nConnection: close\r\n\r\n");
        Assert.StartsWith("HTTP/1.1 404 ", answer);
        Assert.DoesNotContain("outside", answer);
    }

    [Fact]
    public async Task Head_answers_the_headers_without_the_body()
    {
        using var server = Server();
        using var request = new HttpRequestMessage(HttpMethod.Head, server.BaseAddress() + "replays/game%20one.hpr");
        using var answer = await _http.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal(6, answer.Content.Headers.ContentLength);
        Assert.Empty(await answer.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Only_get_and_head_are_taken()
    {
        using var server = Server();
        using var answer = await _http.PostAsync(server.BaseAddress() + "app.html", new StringContent("x"));
        Assert.Equal(HttpStatusCode.MethodNotAllowed, answer.StatusCode);
    }

    [Fact]
    public async Task A_host_other_than_the_loopback_is_refused()
    {
        using var server = Server();
        using var request = new HttpRequestMessage(HttpMethod.Get, server.BaseAddress() + "app.html");
        request.Headers.Host = $"evil.example:{server.Port}";
        using var answer = await _http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, answer.StatusCode);
    }

    [Fact]
    public async Task A_precompressed_sibling_goes_when_the_client_takes_it()
    {
        using var server = Server();
        var url = server.BaseAddress() + "replay-assets/b1/cards.json";
        using var brotli = new HttpRequestMessage(HttpMethod.Get, url);
        brotli.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
        brotli.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("br"));
        using var br = await _http.SendAsync(brotli);
        Assert.Equal("br", Assert.Single(br.Content.Headers.ContentEncoding));
        Assert.Equal("application/json", br.Content.Headers.ContentType!.MediaType);
        Assert.Equal("brotli", await br.Content.ReadAsStringAsync());

        using var gzipOnly = new HttpRequestMessage(HttpMethod.Get, url);
        gzipOnly.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("gzip"));
        gzipOnly.Headers.AcceptEncoding.Add(new StringWithQualityHeaderValue("br", 0));
        using var gz = await _http.SendAsync(gzipOnly);
        Assert.Equal("gzip", Assert.Single(gz.Content.Headers.ContentEncoding));

        Assert.Equal("{\"plain\":true}", await _http.GetStringAsync(url));
    }

    [Fact]
    public async Task Requests_share_one_kept_alive_connection()
    {
        using var server = Server();
        server.BaseAddress();
        var head = $"Host: 127.0.0.1:{server.Port}\r\n";
        var answer = await RawAsync(server,
            $"GET /{server.Token}/ui/logo.svg HTTP/1.1\r\n{head}\r\n" +
            $"GET /{server.Token}/replays/game%20one.hpr HTTP/1.1\r\n{head}Connection: close\r\n\r\n");
        Assert.Equal(2, answer.Split("HTTP/1.1 200 OK").Length - 1);
        Assert.EndsWith("recent", answer);
    }

    [Fact]
    public async Task A_missing_pack_or_player_is_reported_and_its_files_are_404()
    {
        string? player = _player;
        string? pack = _pack;
        using var server = new ReplayPlayerServer(new ReplayPlayerSources(() => player, () => pack, _recent, _saved));
        Assert.Equal(ReplayPlayerState.Ready, server.State);

        pack = null;
        Assert.Equal(ReplayPlayerState.NoAssets, server.State);
        using (var answer = await _http.GetAsync(server.BaseAddress() + "replay-assets/current.json"))
        {
            Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
        }

        player = null;
        Assert.Equal(ReplayPlayerState.NoPlayer, server.State);
        using (var answer = await _http.GetAsync(server.BaseAddress() + "app.html"))
        {
            Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
        }
    }

    [Fact]
    public void An_imported_or_odd_file_gets_no_address()
    {
        using var server = Server();
        Assert.False(ReplayPlayerServer.Serves(ReplayShelf.Imported, "a.hpr"));
        Assert.False(ReplayPlayerServer.Serves(ReplayShelf.Recent, "../a.hpr"));
        Assert.False(ReplayPlayerServer.Serves(ReplayShelf.Recent, "a.txt"));
        Assert.True(ReplayPlayerServer.Serves(ReplayShelf.Saved, "a.hpr"));
        Assert.Throws<ArgumentException>(() => server.UrlFor(ReplayShelf.Imported, "a.hpr", "ru", 0));
        Assert.Equal(0, server.Port);
    }

    [Fact]
    public async Task A_disposed_server_stops_listening()
    {
        var server = Server();
        var root = server.BaseAddress();
        server.Dispose();
        await Assert.ThrowsAnyAsync<HttpRequestException>(() => _http.GetAsync(root + "app.html"));
        Assert.Throws<ObjectDisposedException>(() => server.BaseAddress());
    }

    [Fact]
    public void The_folders_are_found_in_their_order()
    {
        var data = Path.Combine(_root, "data");
        Assert.Null(ReplayPlayerFolders.FindAssets(null, null, data));
        Assert.Equal(_pack, ReplayPlayerFolders.FindAssets(null, _pack, data));
        Assert.Equal(_pack, ReplayPlayerFolders.FindAssets(_pack, Path.Combine(_root, "nothing"), data));
        Assert.Equal(_pack, ReplayPlayerFolders.FindAssets(Path.Combine(_root, "nothing"), _pack, data));
        Write("data/replay-assets/current.json", "{}");
        Assert.Equal(Path.Combine(data, "replay-assets"), ReplayPlayerFolders.FindAssets("", null, data));

        Assert.Equal(_player, ReplayPlayerFolders.FindPlayer(_player, Path.Combine(_root, "nothing")));
        Assert.Null(ReplayPlayerFolders.FindPlayer(null, Path.Combine(_root, "nothing")));
        Write("app/replay-player/app.html", "x");
        Assert.Equal(Path.Combine(_root, "app", "replay-player"), ReplayPlayerFolders.FindPlayer(null, Path.Combine(_root, "app")));
    }

    private ReplayPlayerServer Server() =>
        new(new ReplayPlayerSources(() => _player, () => _pack, _recent, _saved));

    private string Write(string relative, string text)
    {
        var path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>A request sent as typed (HttpClient would resolve the dots away), read until the server closes.</summary>
    private static async Task<string> RawAsync(ReplayPlayerServer server, string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, server.Port);
        var stream = client.GetStream();
        await stream.WriteAsync(Encoding.ASCII.GetBytes(request));
        using var reader = new StreamReader(stream, Encoding.Latin1);
        return await reader.ReadToEndAsync();
    }
}
