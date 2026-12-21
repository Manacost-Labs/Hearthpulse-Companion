using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Replay3D;

namespace Hearthpulse.Tests;

/// <summary>
/// The site's pack downloaded ahead (<c>docs/replay-3d.md</c>, "Downloaded ahead"; the player's <c>docs/player.md</c>,
/// "Preload: files.json"): only the board's core files, each checked by size and SHA-256, the manifest against its hash,
/// the marker written last, the old build gone after the switch, a pause while in a game, the board without the network,
/// "Download again", and the cache's limit sparing the files downloaded ahead.
/// </summary>
public sealed class ReplaySitePackPreloadTests : IDisposable
{
    private const string Build = "37.2.2.260747-847d2684";
    private readonly string _root = TestDataFolder.Scratch("hp-site-preload");
    private readonly ReplaySitePackTests.FakeSite _site = new();
    private readonly HttpClient _http;
    private readonly byte[] _board = Encoding.UTF8.GetBytes("the board's model");
    private readonly byte[] _shader = Encoding.UTF8.GetBytes("a shader");
    private readonly byte[] _card = Encoding.UTF8.GetBytes("a card's picture");
    private readonly byte[] _manifest = Encoding.UTF8.GetBytes("{\"files\":[]}");

    public ReplaySitePackPreloadTests()
    {
        _http = new HttpClient(_site);
        _site.Files["current.json"] = Encoding.UTF8.GetBytes("{\"build\":\"" + Build + "\"}");
        _site.Files[Build + "/manifest.json"] = _manifest;
        _site.Files[Build + "/scene/board.glb"] = _board;
        _site.Files[Build + "/scene/shader.bin"] = _shader;
        _site.Files[Build + "/cards/a.webp"] = _card;
        _site.Files[Build + "/files.json"] = FileList(Build, _manifest, ("scene/board.glb", _board, "core"), ("scene/shader.bin", _shader, "core"), ("cards/a.webp", _card, "cards"));
    }

    public void Dispose()
    {
        _http.Dispose();
        TestDataFolder.TryDelete(_root);
    }

    private string Cache => Path.Combine(_root, "cache");

    private ReplaySitePack Pack(long limit = ReplaySitePack.DefaultLimit) =>
        new(_http, Cache, limit) { PauseCheck = TimeSpan.FromMilliseconds(5) };

    private static string Sha(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    private static byte[] FileList(string build, byte[] manifest, params (string Path, byte[] Data, string Group)[] files) =>
        JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = 1,
            build,
            manifestSha256 = Sha(manifest),
            files = files.Select(f => new { path = f.Path, size = f.Data.LongLength, sha256 = Sha(f.Data), group = f.Group }),
        });

    [Fact]
    public async Task Only_the_boards_core_files_are_downloaded_and_the_marker_comes_last()
    {
        var pack = Pack();
        var seen = new List<ReplayPackState>();
        pack.StatusChanged += s =>
        {
            lock (seen)
            {
                seen.Add(s.State);
            }
        };
        Assert.Equal(ReplayPackState.NotDownloaded, pack.Status.State);

        Assert.True(await pack.PreloadAsync(() => false));

        Assert.Equal(_board, await File.ReadAllBytesAsync(Path.Combine(pack.Root, Build, "scene", "board.glb")));
        Assert.Equal(_shader, await File.ReadAllBytesAsync(Path.Combine(pack.Root, Build, "scene", "shader.bin")));
        Assert.Equal(_manifest, await File.ReadAllBytesAsync(Path.Combine(pack.Root, Build, "manifest.json")));
        Assert.False(File.Exists(Path.Combine(pack.Root, Build, "cards", "a.webp")));
        Assert.DoesNotContain(Build + "/cards/a.webp", _site.Asked);
        Assert.True(File.Exists(Path.Combine(pack.Root, ".preload.json")));
        Assert.Contains(Build, await File.ReadAllTextAsync(Path.Combine(pack.Root, ReplayPlayerFolders.PackIndex)), StringComparison.Ordinal);
        Assert.Equal(new ReplayPackStatus(ReplayPackState.Ready, _board.Length + _shader.Length, _board.Length + _shader.Length, Build), pack.Status);
        Assert.Equal(100, pack.Status.Percent);
        Assert.Contains(ReplayPackState.Downloading, seen);
        Assert.Equal(ReplayPackState.Ready, seen[^1]);
        Assert.True(pack.DiskBytes() >= _board.Length + _shader.Length);

        // Once per build: the next time nothing is downloaded again (current.json is trusted a few minutes, then asked);
        // a new app reads the marker as ready.
        var asked = _site.Asked.Count;
        Assert.True(await pack.PreloadAsync(() => false));
        Assert.Equal(asked, _site.Asked.Count);
        Assert.True(await Pack().PreloadAsync(() => false));
        Assert.Equal(["current.json"], _site.Asked.Skip(asked));
        Assert.Equal(ReplayPackState.Ready, Pack().Status.State);
    }

    [Theory]
    [InlineData("sha")]
    [InlineData("size")]
    [InlineData("manifest")]
    [InlineData("files.json")]
    public async Task A_file_not_as_files_json_says_fails_the_download_and_nothing_switches(string broken)
    {
        switch (broken)
        {
            case "sha":
                _site.Files[Build + "/scene/shader.bin"] = Encoding.UTF8.GetBytes("a shadeR");
                break;
            case "size":
                _site.Files[Build + "/scene/shader.bin"] = Encoding.UTF8.GetBytes("a shader, longer");
                break;
            case "manifest":
                _site.Files[Build + "/manifest.json"] = Encoding.UTF8.GetBytes("{\"files\":[1]}");
                break;
            default:
                _site.Files[Build + "/files.json"] = FileList(Build, _manifest, ("../scene/board.glb", _board, "core"));
                break;
        }

        var pack = Pack();
        Assert.False(await pack.PreloadAsync(() => false));
        Assert.Equal(ReplayPackState.Failed, pack.Status.State);
        Assert.False(File.Exists(Path.Combine(pack.Root, ".preload.json")));
        if (broken is "sha" or "size")
        {
            Assert.False(File.Exists(Path.Combine(pack.Root, Build, "scene", "shader.bin")));
        }
    }

    [Fact]
    public async Task The_switch_removes_the_old_build_and_the_board_opens_without_the_network()
    {
        var old = Directory.CreateDirectory(Path.Combine(Cache, "37.1.0.1", "scene")).FullName;
        await File.WriteAllTextAsync(Path.Combine(old, "board.glb"), "the old board");
        Directory.CreateDirectory(Path.Combine(Cache, "not a build"));

        var pack = Pack();
        Assert.True(await pack.PreloadAsync(() => false));
        Assert.False(Directory.Exists(Path.Combine(Cache, "37.1.0.1")));
        Assert.True(Directory.Exists(Path.Combine(Cache, "not a build")));

        // The site out of reach: the build downloaded ahead is the pack, its board files served from the cache.
        _site.Offline = true;
        var offline = Pack();
        Assert.True(await offline.IsReachableAsync(fresh: true));
        var index = await offline.FileAsync([ReplayPlayerFolders.PackIndex], CancellationToken.None);
        Assert.Contains(Build, await File.ReadAllTextAsync(index!), StringComparison.Ordinal);
        Assert.NotNull(await offline.FileAsync([Build, "scene", "board.glb"], CancellationToken.None));
        Assert.Null(await offline.FileAsync([Build, "cards", "a.webp"], CancellationToken.None));
    }

    [Fact]
    public async Task While_in_a_game_the_download_waits()
    {
        var pack = Pack();
        var paused = new List<ReplayPackStatus>();
        pack.StatusChanged += s =>
        {
            if (s.State == ReplayPackState.Paused)
            {
                lock (paused)
                {
                    paused.Add(s);
                }
            }
        };
        // Signalled from the check itself, not polled against the clock: on a loaded machine (check.ps1 runs the test
        // projects side by side) a fixed wait could pass before the download even reached its first file.
        var checks = 0;
        var inGame = true;
        var lookedAgain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var run = pack.PreloadAsync(() =>
        {
            // The first check reports Paused; by the fourth it has waited and looked again three times.
            if (Interlocked.Increment(ref checks) >= 4)
            {
                lookedAgain.TrySetResult();
            }

            return Volatile.Read(ref inGame);
        });

        // A second call joins the running download.
        Assert.Same(run, pack.PreloadAsync(() => false));
        await lookedAgain.Task.WaitAsync(TimeSpan.FromMinutes(2));

        Assert.False(run.IsCompleted);
        Assert.Equal(ReplayPackState.Paused, pack.Status.State);
        Assert.False(File.Exists(Path.Combine(pack.Root, Build, "scene", "board.glb")));
        Volatile.Write(ref inGame, false);
        Assert.True(await run.WaitAsync(TimeSpan.FromMinutes(2)));
        Assert.NotEmpty(paused);
        Assert.Equal(ReplayPackState.Ready, pack.Status.State);
    }

    [Fact]
    public async Task A_site_without_its_pack_yet_puts_the_download_off_without_an_error()
    {
        _site.Files.Remove("current.json");
        var pack = Pack();
        var seen = new List<ReplayPackState>();
        pack.StatusChanged += s =>
        {
            lock (seen)
            {
                seen.Add(s.State);
            }
        };

        Assert.False(await pack.PreloadAsync(() => false));
        Assert.Equal(ReplayPackState.Unavailable, pack.Status.State);
        Assert.DoesNotContain(ReplayPackState.Failed, seen);
        Assert.Equal(["current.json"], _site.Asked);

        // Out of reach is another matter: that one is a failure.
        _site.Offline = true;
        Assert.False(await pack.PreloadAsync(() => false));
        Assert.Equal(ReplayPackState.Failed, pack.Status.State);

        // Once the site publishes it, the same pack downloads.
        _site.Offline = false;
        _site.Files["current.json"] = Encoding.UTF8.GetBytes("{\"build\":\"" + Build + "\"}");
        Assert.True(await pack.PreloadAsync(() => false));
        Assert.Equal(ReplayPackState.Ready, pack.Status.State);
    }

    [Fact]
    public async Task Download_again_forgets_the_whole_pack()
    {
        var pack = Pack();
        Assert.True(await pack.PreloadAsync(() => false));
        Assert.NotNull(await pack.FileAsync([Build, "cards", "a.webp"], CancellationToken.None));

        await pack.ForgetAsync();
        Assert.Equal(ReplayPackState.NotDownloaded, pack.Status.State);
        Assert.False(File.Exists(Path.Combine(pack.Root, ".preload.json")));
        Assert.False(File.Exists(Path.Combine(pack.Root, ReplayPlayerFolders.PackIndex)));
        Assert.False(Directory.Exists(Path.Combine(pack.Root, Build)));

        // Fetched anew from the site on the next ask.
        var asked = _site.Asked.Count;
        Assert.NotNull(await pack.FileAsync([Build, "scene", "board.glb"], CancellationToken.None));
        Assert.Contains(Build + "/scene/board.glb", _site.Asked.Skip(asked));
    }

    [Fact]
    public async Task The_caches_limit_spares_the_files_downloaded_ahead()
    {
        var pack = Pack(limit: 40);
        Assert.True(await pack.PreloadAsync(() => false));
        var card = await pack.FileAsync([Build, "cards", "a.webp"], CancellationToken.None);
        pack.Trim();

        Assert.True(File.Exists(Path.Combine(pack.Root, Build, "scene", "board.glb")));
        Assert.True(File.Exists(Path.Combine(pack.Root, Build, "scene", "shader.bin")));
        Assert.True(File.Exists(Path.Combine(pack.Root, ".preload.json")));
        Assert.False(File.Exists(card));
    }

    [Fact]
    public void Files_json_is_taken_only_as_the_players_contract_says()
    {
        var good = FileList(Build, _manifest, ("scene/board.glb", _board, "core"), ("cards/a.webp", _card, "cards"));
        var list = ReplaySitePack.FileListOf(good, Build);
        Assert.NotNull(list);
        Assert.Equal(Sha(_manifest), list.ManifestSha256);
        Assert.Equal([true, false], list.Files.Select(f => f.Core));
        Assert.Null(ReplaySitePack.FileListOf(good, "37.2.2.1"));

        string Json(string build = Build, int schema = 1, string manifest = "", string path = "scene/board.glb", long size = 3, string sha = "") =>
            JsonSerializer.Serialize(new
            {
                schema,
                build,
                manifestSha256 = manifest.Length == 0 ? Sha(_manifest) : manifest,
                files = new[] { new { path, size, sha256 = sha.Length == 0 ? Sha(_board) : sha, group = "core" } },
            });

        Assert.NotNull(ReplaySitePack.FileListOf(Encoding.UTF8.GetBytes(Json()), Build));
        foreach (var bad in new[]
                 {
                     Json(schema: 2), Json(manifest: "abc"), Json(sha: new string('g', 64)), Json(size: -1), Json(size: 65L * 1024 * 1024),
                     Json(path: "../x"), Json(path: "scene/../../x"), Json(path: "scene\\board.glb"), Json(path: ".hidden/x"),
                     Json(path: "/scene/x"), Json(path: "scene//x"), Json(path: ""), "[]", "not json",
                 })
        {
            Assert.Null(ReplaySitePack.FileListOf(Encoding.UTF8.GetBytes(bad), Build));
        }
    }

    [Theory]
    [InlineData("scene/board.glb", true)]
    [InlineData("a.bin", true)]
    [InlineData("..", false)]
    [InlineData("a/../b", false)]
    [InlineData("a\\b", false)]
    [InlineData(".tmp/a", false)]
    [InlineData("/a", false)]
    [InlineData("a/", false)]
    [InlineData("", false)]
    public void A_pack_path_is_plain_segments(string path, bool plain) => Assert.Equal(plain, ReplaySitePack.IsPackPath(path));

    [Theory]
    [InlineData("37.2.2.260747", true)]
    [InlineData("37.2.2.260747-847d2684", true)]
    [InlineData("build_7", true)]
    [InlineData("latest.", false)]
    [InlineData("-x", false)]
    [InlineData(".tmp", false)]
    [InlineData("a/b", false)]
    [InlineData("", false)]
    public void A_build_name_is_a_plain_folder_name(string name, bool build)
    {
        Assert.Equal(build, ReplaySitePack.IsBuild(name));
        Assert.False(ReplaySitePack.IsBuild(new string('1', 65)));
    }
}
