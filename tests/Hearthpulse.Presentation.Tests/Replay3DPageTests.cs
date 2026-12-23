using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Replay3D;
using AvaReplay3D = Hearthpulse.UI.Main.Match.Replay3DViewModel;
using WpfMain = Hearthpulse.App.Main.MainViewModel;
using WpfReplay3D = Hearthpulse.App.Main.Match.Replay3DViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// What the player's page tells the app (docs/replay-3d.md, "What the page tells"), in both hosts: the load's thin bar,
/// the turn list, the card tooltip, the error notices with "Retry" and "Download again", the table standing in for a
/// replay the player cannot show, an older player that tells only its step, and Settings' line for the pack downloaded
/// ahead.
/// </summary>
public sealed class Replay3DPageTests : IDisposable
{
    private const string Build = "37.2.2.260747";
    private static readonly Uri Page = new("http://127.0.0.1:1/token/app.html?src=replays%2Fa.hpr&lang=en");

    private const string Ready =
        """{"type":"hp-replay-ready","mode":"constructed","steps":6,"turns":[{"turn":0,"firstStep":0,"lastStep":1,"kind":"start"},{"turn":1,"firstStep":2,"lastStep":3,"kind":"turn","side":"friendly"},{"turn":2,"firstStep":4,"lastStep":5,"kind":"turn","side":"opposing"}]}""";

    private const string BattlegroundsReady =
        """{"type":"hp-replay-ready","mode":"battlegrounds","steps":4,"turns":[{"turn":1,"firstStep":0,"lastStep":1,"kind":"turn","result":"WIN"},{"turn":2,"firstStep":2,"lastStep":3,"kind":"turn","result":"LOSS"}]}""";

    private readonly string _root = Directory.CreateTempSubdirectory("hp-replay3d-page-").FullName;
    private readonly string _player;
    private readonly ReplayPlayerServer _server;

    public Replay3DPageTests()
    {
        _player = Directory.CreateDirectory(Path.Combine(_root, "player")).FullName;
        File.WriteAllText(Path.Combine(_player, ReplayPlayerFolders.PlayerPage), "<!doctype html>");
        _server = new ReplayPlayerServer(new ReplayPlayerSources(() => _player, () => _root, Path.Combine(_root, "recent"), Path.Combine(_root, "saved")));
        File.WriteAllText(Path.Combine(_root, ReplayPlayerFolders.PackIndex), "{}");
    }

    public void Dispose()
    {
        _server.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private WpfReplay3D Wpf(bool redownload = false) =>
        new(_server, "a.hpr", "Rogue vs Mage", Page, ReplayPlayerState.Ready, null) { Redownloadable = () => redownload };

    private AvaReplay3D Ava(bool redownload = false) =>
        new(_server, "a.hpr", "Rogue vs Mage", Page, ReplayPlayerState.Ready, null) { Redownloadable = () => redownload };

    [Fact]
    public void The_load_shows_its_parts_until_the_board_is_ready_and_then_its_turns()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var wpf = Wpf();
        var ava = Ava();
        Assert.False(wpf.IsLoadingPack);

        Assert.True(wpf.ReadPageMessage("""{"type":"hp-replay-progress","loaded":2,"total":5}"""));
        Assert.True(ava.ReadPageMessage("""{"type":"hp-replay-progress","loaded":2,"total":5}"""));
        Assert.True(wpf.IsLoadingPack);
        Assert.Equal(0.4, wpf.LoadProgress, 3);
        Assert.Equal(Loc.F("Replay3D.LoadingPart", 2, 5), ava.LoadTip);
        Assert.False(wpf.HasTurns);

        Assert.True(wpf.ReadPageMessage(Ready));
        Assert.True(ava.ReadPageMessage(Ready));
        Assert.False(wpf.IsLoadingPack);
        Assert.False(ava.IsLoadingPack);
        Assert.Equal(
            [Loc.T("Replay3D.Turn.Start"), Loc.F("Replay3D.Turn.With", 1, Loc.T("Replay3D.Turn.Friendly")), Loc.F("Replay3D.Turn.With", 2, Loc.T("Replay3D.Turn.Opposing"))],
            wpf.TurnItems.Select(t => t.Label));
        Assert.Equal(wpf.TurnItems.Select(t => t.Label), ava.TurnItems.Select(t => t.Label));

        // The list follows the board; picking a turn sends the board to its first step.
        Assert.True(wpf.ReadPageMessage("""{"type":"hp-replay-step","step":3,"turn":1}"""));
        Assert.Same(wpf.TurnItems[1], wpf.SelectedTurn);
        var asked = new List<int>();
        wpf.GoToRequested += (_, step) => asked.Add(step);
        wpf.SelectedTurn = wpf.TurnItems[2];
        Assert.Equal([4], asked);

        // Battlegrounds: each combat's result.
        Assert.True(ava.ReadPageMessage(BattlegroundsReady));
        Assert.Equal(
            [Loc.F("Replay3D.Turn.With", 1, Loc.T("Replay3D.Turn.Win")), Loc.F("Replay3D.Turn.With", 2, Loc.T("Replay3D.Turn.Loss"))],
            ava.TurnItems.Select(t => t.Label));
    }

    [Fact]
    public void The_card_under_the_pointer_shows_the_apps_tooltip()
    {
        var wpf = Wpf();
        Assert.False(wpf.ShowCardTip);

        Assert.True(wpf.ReadPageMessage("""{"type":"hp-replay-card","cardId":"EX1_001","zone":"hand","side":"friendly"}"""));
        Assert.True(wpf.ShowCardTip);
        Assert.Equal("EX1_001", wpf.CardTipCard);
        Assert.Null(wpf.CardTipBattlegrounds);
        Assert.False(wpf.CardTipOnRight);

        Assert.True(wpf.ReadPageMessage("""{"type":"hp-replay-card","cardId":null}"""));
        Assert.False(wpf.ShowCardTip);
        Assert.Null(wpf.CardTipCard);

        // Battlegrounds: its own render; the leaderboard on the left puts the tooltip at the right edge.
        var ava = Ava();
        Assert.True(ava.ReadPageMessage(BattlegroundsReady));
        Assert.True(ava.ReadPageMessage("""{"type":"hp-replay-card","cardId":"TB_BaconShop_HERO_01","zone":"leaderboard","side":"opposing"}"""));
        Assert.Equal("TB_BaconShop_HERO_01", ava.CardTipBattlegrounds);
        Assert.Null(ava.CardTipCard);
        Assert.True(ava.CardTipOnRight);

        // An error hides it.
        Assert.True(ava.ReadPageMessage("""{"type":"hp-replay-error","code":"other","detail":"x"}"""));
        Assert.False(ava.ShowCardTip);
    }

    [Theory]
    [InlineData("pack-missing", "PackMissing", false)]
    [InlineData("pack-broken", "PackBroken", true)]
    [InlineData("pack-version", "PackVersion", true)]
    [InlineData("replay-unsupported", "ReplayUnsupported", false)]
    [InlineData("webgl", "WebGl", false)]
    [InlineData("something-new", "Other", false)]
    public void Each_error_has_its_notice_with_retry_and_a_broken_pack_offers_download_again(string code, string key, bool redownload)
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        foreach (var site in new[] { true, false })
        {
            var wpf = Wpf(redownload: site);
            var ava = Ava(redownload: site);
            Assert.True(wpf.ReadPageMessage("""{"type":"hp-replay-error","code":"CODE","detail":"why"}""".Replace("CODE", code, StringComparison.Ordinal)));
            Assert.True(ava.ReadPageMessage("""{"type":"hp-replay-error","code":"CODE"}""".Replace("CODE", code, StringComparison.Ordinal)));

            foreach (var (player, notice, error, again, title, text) in new[]
            {
                (wpf.ShowPlayer, wpf.ShowNotice, wpf.ShowError, wpf.ShowRedownload, wpf.NoticeTitle, wpf.NoticeText),
                (ava.ShowPlayer, ava.ShowNotice, ava.ShowError, ava.ShowRedownload, ava.NoticeTitle, ava.NoticeText),
            })
            {
                Assert.False(player);
                Assert.True(notice);
                Assert.True(error);
                Assert.Equal(redownload && site, again);
                Assert.Equal(Loc.T($"Replay3D.Error.{key}.Title"), title);
                Assert.Equal(Loc.T(redownload && !site ? $"Replay3D.Error.{key}.OwnText" : $"Replay3D.Error.{key}.Text"), text);
                Assert.False(string.IsNullOrWhiteSpace(text));
            }

            // "Retry": the page again, its load from the start.
            wpf.Retry.Execute(null);
            Assert.True(wpf.ShowPlayer);
            Assert.False(wpf.ShowError);
            Assert.Null(wpf.Ready);
        }
    }

    [Fact]
    public void An_older_player_that_tells_only_its_step_works_as_before()
    {
        var wpf = Wpf();
        Assert.True(wpf.ReadPageMessage("""{"type":"hp-replay-step","step":4,"turn":2}"""));
        Assert.Equal(4, wpf.CurrentStep);
        Assert.False(wpf.IsLoadingPack);
        Assert.False(wpf.HasTurns);
        Assert.Null(wpf.Ready);
        Assert.False(wpf.ShowCardTip);
        Assert.False(wpf.ShowError);
        Assert.True(wpf.ShowPlayer);
    }

    [Fact]
    public void A_replay_the_player_cannot_show_leaves_the_table_with_its_reason()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var history = TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));
        var store = new ReplayStore(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N")));
        var game = new GameRecord
        {
            Key = "replay3d-unsupported", StartedAt = new DateTime(2026, 12, 18, 11, 0, 0), EndedAt = new DateTime(2026, 12, 18, 11, 6, 0),
            Mode = "Ranked", GameType = "GT_RANKED", Format = "FT_STANDARD", Result = "Win", PlayerClass = "MAGE", OpponentClass = "WARRIOR", Turns = 3,
        };
        game = game with { Replay = store.Save(game.Key, ReplayFile.Write(new ReplayHeader(), MatchStepExportTests.ConstructedEvents)) };
        Directory.CreateDirectory(Path.Combine(_root, "recent"));
        File.WriteAllText(Path.Combine(_root, "recent", "a.hpr"), "hpr");
        var main = new WpfMain(history, new AppSettings(), TestApp.Data) { Background = BackgroundWork.Inline, ReplayPlayer = _server };
        var model = new Hearthpulse.App.Main.Match.MatchViewModel(main);
        model.Show(MatchPage.Load(game, store, CardDb.Empty, null));
        model.SetReplay3D(ReplayShelf.Recent, "a.hpr");
        model.Replay3DInline = true;
        var board = Assert.IsType<WpfReplay3D>(model.Inline3D);

        // Loading: the tab's thin bar; ready: the turn list on the switch row.
        Assert.True(board.ReadPageMessage("""{"type":"hp-replay-progress","loaded":1,"total":5}"""));
        Assert.True(model.Inline3DLoading);
        Assert.Equal(0.2, model.Inline3DProgress, 3);
        Assert.True(board.ReadPageMessage(Ready));
        Assert.False(model.Inline3DLoading);
        Assert.True(model.ShowInline3DTurns);
        Assert.Equal(3, model.Inline3DTurns.Count);

        Assert.True(board.ReadPageMessage("""{"type":"hp-replay-error","code":"webgl","detail":"context lost"}"""));
        Assert.Null(model.Inline3D);
        Assert.True(model.Replay3DOffline);
        Assert.True(model.ShowReplay2D);
        Assert.False(model.ShowInline3DTurns);
        Assert.Equal(Loc.T("Replay3D.NoWebGl"), model.Replay3DOfflineText);

        // "Retry" opens the board again; a replay the player does not read says so.
        model.RetryReplay3D.Execute(null);
        Assert.False(model.Replay3DOffline);
        board = Assert.IsType<WpfReplay3D>(model.Inline3D);
        Assert.True(board.ReadPageMessage("""{"type":"hp-replay-error","code":"replay-unsupported"}"""));
        Assert.True(model.Replay3DOffline);
        Assert.Equal(Loc.T("Replay3D.Unsupported"), model.Replay3DOfflineText);

        // This is a property of the file. The next supported game starts on the board without Retry.
        File.WriteAllText(Path.Combine(_root, "recent", "b.hpr"), "hpr");
        model.SetReplay3D(ReplayShelf.Recent, "b.hpr");
        Assert.False(model.Replay3DOffline);
        Assert.Equal("b.hpr", model.Inline3D?.Key);

        // A broken pack is not the table's: the board's page shows its notice in place.
        board = Assert.IsType<WpfReplay3D>(model.Inline3D);
        Assert.True(board.ReadPageMessage("""{"type":"hp-replay-error","code":"pack-broken"}"""));
        Assert.Same(board, model.Inline3D);
        Assert.False(model.Replay3DOffline);
        Assert.True(board.ShowError);
    }

    [Fact]
    public async Task Settings_shows_the_pack_downloaded_ahead_and_download_now_fetches_it()
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var manifest = "{\"files\":[]}"u8.ToArray();
        var board = "the board"u8.ToArray();
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["current.json"] = Encoding.UTF8.GetBytes("{\"build\":\"" + Build + "\"}"),
            [Build + "/manifest.json"] = manifest,
            [Build + "/scene/board.glb"] = board,
            [Build + "/files.json"] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = 1,
                build = Build,
                manifestSha256 = Convert.ToHexStringLower(SHA256.HashData(manifest)),
                files = new[] { new { path = "scene/board.glb", size = board.LongLength, sha256 = Convert.ToHexStringLower(SHA256.HashData(board)), group = "core" } },
            }),
        };
        using var http = new HttpClient(new Site(files));
        var pack = new ReplaySitePack(http, Path.Combine(_root, "cache"));
        using var server = new ReplayPlayerServer(new ReplayPlayerSources(() => _player, () => null, Path.Combine(_root, "recent"), Path.Combine(_root, "saved"), pack));
        var history = TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));
        var main = new WpfMain(history, new AppSettings(), TestApp.Data)
        {
            Background = BackgroundWork.Inline, PreloadIdle = TimeSpan.FromHours(1), ReplayPlayer = server,
        };

        var noPack = ReplayPlayerFolders.FindAssets(null) is null;
        Assert.Equal(noPack, main.ShowReplayPack);
        Assert.Equal(Loc.T("Settings.Replay3D.PackNotDownloaded"), main.ReplayPackStateText);
        Assert.True(main.CanDownloadReplayPack);
        Assert.False(main.ReplayPackBusy);
        // Home's button asks for the board first, and its click starts the download.
        Assert.Equal((!noPack, Loc.T(noPack ? "Main.Home.Watch.Prepare" : "Main.Home.Watch")), (main.HomeBoard.WatchReady, main.HomeBoard.WatchText));

        main.HomeBoard.PrepareReplay3D();
        var waited = DateTime.UtcNow;
        while (main.ReplayPackStateText != Loc.T("Settings.Replay3D.PackReady") && DateTime.UtcNow - waited < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(10);
        }

        Assert.Equal(Loc.T("Settings.Replay3D.PackReady"), main.ReplayPackStateText);
        Assert.Equal((true, Loc.T("Main.Home.Watch")), (main.HomeBoard.WatchReady, main.HomeBoard.WatchText));
        Assert.False(main.CanDownloadReplayPack);
        Assert.Equal(100, main.ReplayPackProgress);
        Assert.True(File.Exists(Path.Combine(pack.Root, Build, "scene", "board.glb")));
        waited = DateTime.UtcNow;
        while (main.ReplayPackSize.Length == 0 && DateTime.UtcNow - waited < TimeSpan.FromSeconds(10))
        {
            await Task.Delay(10);
        }

        Assert.NotEqual(string.Empty, main.ReplayPackSize);
        main.ReplayPlayer = null;
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task The_latest_round_selected_while_the_pack_or_the_player_loads_opens_at_its_duos_combat(bool avalonia, bool changeRound)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var site = new Site(new(StringComparer.Ordinal)
        {
            ["current.json"] = Encoding.UTF8.GetBytes("{\"build\":\"" + Build + "\"}"),
        }) { WaitFor = gate.Task };
        using var http = new HttpClient(site);
        var pack = new ReplaySitePack(http, Path.Combine(_root, "cache"));
        var recent = Directory.CreateDirectory(Path.Combine(_root, "recent")).FullName;
        File.WriteAllText(Path.Combine(recent, "duos.hpr"), "hpr");
        using var server = new ReplayPlayerServer(new ReplayPlayerSources(() => _player, () => null, recent, Path.Combine(_root, "saved"), pack));
        var history = TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));
        dynamic main = avalonia
            ? new Hearthpulse.UI.Main.MainViewModel(history, new AppSettings(), TestApp.Data)
            {
                Background = Hearthpulse.UI.Infrastructure.BackgroundWork.Inline, PreloadIdle = TimeSpan.FromHours(1), ReplayPlayer = server,
            }
            : new WpfMain(history, new AppSettings(), TestApp.Data)
            {
                Background = BackgroundWork.Inline, PreloadIdle = TimeSpan.FromHours(1), ReplayPlayer = server,
            };
        dynamic model = avalonia
            ? new Hearthpulse.UI.Main.Match.MatchViewModel((Hearthpulse.UI.Main.MainViewModel)main)
            : new Hearthpulse.App.Main.Match.MatchViewModel((WpfMain)main);
        var page = MatchFightLinkTests.Page(duos: true);
        model.Show(page);
        model.SetReplay3D(ReplayShelf.Recent, "duos.hpr");
        model.Replay3DInline = true;
        await Until(() => site.Asked > 0);
        Assert.True((bool)model.Replay3DPending);
        Assert.Equal(0, (int)model.Frame);
        model.SetTab.Execute("Rounds");
        model.Rounds[1].ShowCombat.Execute(null);
        var combat = page.CombatFrame(2);
        Assert.True(combat > 0);
        Assert.Equal(combat, (int)model.Frame);
        gate.SetResult();
        await Until(() => model.Inline3D is not null || model.Replay3DOffline);
        dynamic board = model.Inline3D;
        Assert.Equal(combat, ReplayEmbed.StepOf((Uri)board.Url));
        if (changeRound)
        {
            model.SetTab.Execute("Rounds");
            model.Rounds[0].ShowCombat.Execute(null);
            combat = page.CombatFrame(1);
            Assert.Equal(3, combat);
            Assert.Equal(combat, (int)model.Frame);
        }

        // The player condensed the turns. Each battle starts at a different index from the table's.
        var ready = BattlegroundsReady.Replace("\"result\":\"LOSS\"", "\"combatStep\":3,\"result\":\"LOSS\"", StringComparison.Ordinal)
            .Replace("\"result\":\"WIN\"", "\"combatStep\":1,\"result\":\"WIN\"", StringComparison.Ordinal);
        Assert.True((bool)board.ReadPageMessage(ready));
        var target = changeRound ? 1 : 3;
        Assert.Equal(target, (int)board.CurrentStep);
        Assert.Equal(combat, (int)model.TableStep(target));
        Assert.True((bool)board.ReadPageMessage(JsonSerializer.Serialize(new { type = "hp-replay-step", step = target, turn = changeRound ? 1 : 2 })));
        model.Replay2DInline = true;
        Assert.Equal(combat, (int)model.Frame);
        main.ReplayPlayer = null;
    }

    [Fact]
    public async Task Before_the_site_publishes_its_pack_the_table_stays_and_says_the_board_comes_later()
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var site = new Site(files);
        using var http = new HttpClient(site);
        var pack = new ReplaySitePack(http, Path.Combine(_root, "cache"));
        using var server = new ReplayPlayerServer(new ReplayPlayerSources(() => _player, () => null, Path.Combine(_root, "recent"), Path.Combine(_root, "saved"), pack));
        var history = TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));
        var store = new ReplayStore(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N")));
        var game = new GameRecord
        {
            Key = "replay3d-not-yet", StartedAt = new DateTime(2026, 12, 18, 11, 0, 0), EndedAt = new DateTime(2026, 12, 18, 11, 6, 0),
            Mode = "Ranked", GameType = "GT_RANKED", Format = "FT_STANDARD", Result = "Win", PlayerClass = "MAGE", OpponentClass = "WARRIOR", Turns = 3,
        };
        game = game with { Replay = store.Save(game.Key, ReplayFile.Write(new ReplayHeader(), MatchStepExportTests.ConstructedEvents)) };
        Directory.CreateDirectory(Path.Combine(_root, "recent"));
        File.WriteAllText(Path.Combine(_root, "recent", "a.hpr"), "hpr");
        var main = new WpfMain(history, new AppSettings(), TestApp.Data)
        {
            Background = BackgroundWork.Inline, PreloadIdle = TimeSpan.FromHours(1), ReplayPlayer = server,
        };
        var model = new Hearthpulse.App.Main.Match.MatchViewModel(main);
        model.Show(MatchPage.Load(game, store, CardDb.Empty, null));
        model.SetReplay3D(ReplayShelf.Recent, "a.hpr");

        // The board chosen: the site answers 404, the table stays with the line that the board comes later.
        model.Replay3DInline = true;
        await Until(() => model.Replay3DOffline);
        Assert.Null(model.Inline3D);
        Assert.False(model.Replay3DPending);
        Assert.True(model.ShowReplay2D);
        Assert.Equal(Loc.T("Replay3D.NotYet"), model.Replay3DOfflineText);
        Assert.True(server.SiteNotPublished);

        // Nothing asks the site again by itself: only "Retry" does, once.
        var asked = site.Asked;
        await Task.Delay(100);
        Assert.Equal(asked, site.Asked);
        model.RetryReplay3D.Execute(null);
        await Until(() => model.Replay3DOffline);
        Assert.Equal(asked + 1, site.Asked);
        Assert.Equal(Loc.T("Replay3D.NotYet"), model.Replay3DOfflineText);

        // The window says the same, in both hosts; "Check again" keeps saying it.
        var wpf = new WpfReplay3D(server, "a.hpr", "Rogue vs Mage", Page, ReplayPlayerState.NoAssets, null) { Background = BackgroundWork.Inline };
        var ava = new AvaReplay3D(server, "a.hpr", "Rogue vs Mage", Page, ReplayPlayerState.NoAssets, null) { Background = Hearthpulse.UI.Infrastructure.BackgroundWork.Inline };
        Assert.Equal(Loc.T("Replay3D.NotYet.Title"), wpf.NoticeTitle);
        Assert.Equal(Loc.T("Replay3D.NotYet.Title"), ava.NoticeTitle);
        Assert.Contains(ReplayPlayerFolders.DefaultAssets, ava.NoticeText, StringComparison.Ordinal);
        wpf.CheckAgain.Execute(null);
        await Until(() => wpf.Status.Length > 0);
        Assert.Equal(Loc.T("Replay3D.StillNotYet"), wpf.Status);
        Assert.Equal(Loc.T("Replay3D.NotYet.Title"), wpf.NoticeTitle);

        // Settings → Data: "not available yet", not a failure; "Download now" stays and asks once.
        main.DownloadReplayPack.Execute(null);
        await Until(() => main.ReplayPackStateText == Loc.T("Settings.Replay3D.PackUnavailable"));
        Assert.True(main.CanDownloadReplayPack);
        Assert.False(main.ReplayPackBusy);
        Assert.NotEqual(Loc.T("Settings.Replay3D.PackFailed"), main.ReplayPackStateText);
        main.ReplayPlayer = null;
    }

    private static async Task Until(Func<bool> done)
    {
        var waited = DateTime.UtcNow;
        while (!done() && DateTime.UtcNow - waited < TimeSpan.FromSeconds(30))
        {
            await Task.Delay(10);
        }

        Assert.True(done());
    }

    /// <summary>hearthpulse.net's pack folder in memory.</summary>
    private sealed class Site(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        private int _asked;
        public Task WaitFor { get; init; } = Task.CompletedTask;

        /// <summary>How many requests reached the site.</summary>
        public int Asked => Volatile.Read(ref _asked);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _asked);
            await WaitFor.WaitAsync(cancellationToken);
            var path = Uri.UnescapeDataString(request.RequestUri!.AbsolutePath["/replay-assets/".Length..]);
            var response = files.TryGetValue(path, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound);
            response.RequestMessage = request;
            return response;
        }
    }
}
