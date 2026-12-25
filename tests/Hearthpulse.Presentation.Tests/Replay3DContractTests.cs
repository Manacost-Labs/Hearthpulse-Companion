using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Replay3D;
using AvaMain = Hearthpulse.UI.Main.MainViewModel;
using AvaReplay3D = Hearthpulse.UI.Main.Match.Replay3DViewModel;
using WpfMain = Hearthpulse.App.Main.MainViewModel;
using WpfReplay3D = Hearthpulse.App.Main.Match.Replay3DViewModel;
using WpfWindow = Hearthpulse.App.Main.Match.ReplayPlayerWindow;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The 3D replay (docs/replay-3d.md) in both hosts: the window's notice for each state (no pack, no web view), "Check
/// again" and "Open in browser", the Settings card's pack folder, which file of a match the player gets, and the WPF
/// window built off screen with its notice. The web view itself is not started here (no window is shown).
/// </summary>
public sealed class Replay3DContractTests : IDisposable
{
    private static readonly Uri Page = new("http://127.0.0.1:1/token/app.html?src=replays%2Fa.hpr&lang=en");
    private readonly string _root = Directory.CreateTempSubdirectory("hp-replay3d-").FullName;
    private readonly string _player;
    private readonly string _pack;
    private readonly ReplayPlayerServer _server;
    private string? _assets;

    public Replay3DContractTests()
    {
        _player = Directory.CreateDirectory(Path.Combine(_root, "player")).FullName;
        File.WriteAllText(Path.Combine(_player, ReplayPlayerFolders.PlayerPage), "<!doctype html>");
        _pack = Directory.CreateDirectory(Path.Combine(_root, "pack")).FullName;
        _server = new ReplayPlayerServer(new ReplayPlayerSources(() => _player, () => _assets, Path.Combine(_root, "recent"), Path.Combine(_root, "saved")));
    }

    public void Dispose()
    {
        _server.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private void BuildPack() => File.WriteAllText(Path.Combine(_pack, ReplayPlayerFolders.PackIndex), "{}");

    [Fact]
    public void A_missing_pack_shows_the_notice_with_the_build_command_and_check_again_loads_the_page()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var wpf = new WpfReplay3D(_server, "a.hpr", "Rogue vs Mage", Page, ReplayPlayerState.NoAssets, @"C:\Games\Hearthstone") { Background = BackgroundWork.Inline };
        var ava = new AvaReplay3D(_server, "a.hpr", "Rogue vs Mage", Page, ReplayPlayerState.NoAssets, @"C:\Games\Hearthstone") { Background = Hearthpulse.UI.Infrastructure.BackgroundWork.Inline };

        foreach (var (title, notice, text, command, showCommand, player, browser) in new[]
        {
            (wpf.Title, wpf.NoticeTitle, wpf.NoticeText, wpf.BuildCommand, wpf.ShowBuildCommand, wpf.ShowPlayer, wpf.CanOpenInBrowser),
            (ava.Title, ava.NoticeTitle, ava.NoticeText, ava.BuildCommand, ava.ShowBuildCommand, ava.ShowPlayer, ava.CanOpenInBrowser),
        })
        {
            Assert.Equal(Loc.F("Replay3D.WindowTitle", "Rogue vs Mage"), title);
            Assert.Equal(Loc.T("Replay3D.NoAssets.Title"), notice);
            Assert.Equal(Loc.F("Replay3D.NoAssets.Text", ReplayPlayerFolders.DefaultAssets), text);
            Assert.Contains(@"C:\Games\Hearthstone", command, StringComparison.Ordinal);
            Assert.Contains(ReplayPlayerFolders.DefaultAssets, command, StringComparison.Ordinal);
            Assert.True(showCommand);
            Assert.False(player);
            Assert.False(browser);
        }

        // Still no pack: the line says where to look; then the pack is there and the page shows.
        wpf.CheckAgain.Execute(null);
        ava.CheckAgain.Execute(null);
        Assert.Equal(Loc.T("Replay3D.StillMissing"), wpf.Status);
        Assert.Equal(Loc.T("Replay3D.StillMissing"), ava.Status);
        BuildPack();
        _assets = _pack;
        wpf.CheckAgain.Execute(null);
        ava.CheckAgain.Execute(null);
        Assert.True(wpf.ShowPlayer);
        Assert.True(ava.ShowPlayer);
        Assert.False(wpf.ShowNotice);
        Assert.Equal(string.Empty, wpf.Status);
        Assert.Equal(string.Empty, ava.BuildCommand);
    }

    [Fact]
    public void No_web_view_shows_its_notice_and_the_browser_gets_the_same_page()
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var opened = new List<Uri>();
        var wpf = new WpfReplay3D(_server, "a.hpr", "Поля сражений", Page, ReplayPlayerState.Ready, null) { OpenBrowser = u => { opened.Add(u); return true; } };
        var ava = new AvaReplay3D(_server, "a.hpr", "Поля сражений", Page, ReplayPlayerState.Ready, null) { OpenBrowser = _ => false };
        Assert.True(wpf.ShowPlayer);

        wpf.WebViewMissing = true;
        ava.WebViewMissing = true;
        foreach (var (notice, text, player, browser, command) in new[]
        {
            (wpf.NoticeTitle, wpf.NoticeText, wpf.ShowPlayer, wpf.CanOpenInBrowser, wpf.ShowBuildCommand),
            (ava.NoticeTitle, ava.NoticeText, ava.ShowPlayer, ava.CanOpenInBrowser, ava.ShowBuildCommand),
        })
        {
            Assert.Equal(Loc.T("Replay3D.NoWebView.Title"), notice);
            Assert.Equal(Loc.T("Replay3D.NoWebView.Text"), text);
            Assert.False(player);
            Assert.True(browser);
            Assert.False(command);
        }

        wpf.OpenInBrowser.Execute(null);
        ava.OpenInBrowser.Execute(null);
        Assert.Equal([Page], opened);
        Assert.Equal(string.Empty, wpf.Status);
        Assert.Equal(Loc.T("Replay3D.BrowserFailed"), ava.Status);
    }

    [Fact]
    public void The_player_gets_a_history_game_from_recent_and_a_library_file_from_its_shelf()
    {
        var prefix = MatchPage.FileKeyPrefix;
        Assert.Equal((ReplayShelf.Recent, "2026-12-01 a.hpr"), WpfMain.Replay3DFileOf("history-key", "2026-12-01 a.hpr"));
        Assert.Equal((ReplayShelf.Recent, (string?)null), WpfMain.Replay3DFileOf("history-key", null));
        Assert.Equal((ReplayShelf.Saved, "b.hpr"), AvaMain.Replay3DFileOf(prefix + "Saved/b.hpr", null));
        Assert.Equal((ReplayShelf.Imported, "c.hpr"), AvaMain.Replay3DFileOf(prefix + "Imported/c.hpr", null));
        Assert.Equal((ReplayShelf.Imported, (string?)null), WpfMain.Replay3DFileOf(prefix + "nonsense", null));
        // An imported file is not served: the match page has no button for it.
        Assert.False(ReplayPlayerServer.Serves(ReplayShelf.Imported, "c.hpr"));
        Assert.True(ReplayPlayerServer.Serves(ReplayShelf.Saved, "b.hpr"));
    }

    [Fact]
    public void The_replay_tab_shows_the_3d_board_in_place_of_the_table_and_takes_its_step_back()
    {
        Loc.Instance.SetLanguage(Loc.English);
        BuildPack();
        _assets = _pack;
        var history = TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));
        var store = new ReplayStore(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N")));
        var game = new GameRecord
        {
            Key = "replay3d-inline", StartedAt = new DateTime(2026, 12, 17, 11, 0, 0), EndedAt = new DateTime(2026, 12, 17, 11, 6, 0),
            Mode = "Ranked", GameType = "GT_RANKED", Format = "FT_STANDARD", Result = "Win", PlayerClass = "MAGE", OpponentClass = "WARRIOR", Turns = 3,
        };
        game = game with { Replay = store.Save(game.Key, ReplayFile.Write(new ReplayHeader(), MatchStepExportTests.ConstructedEvents)) };
        Directory.CreateDirectory(Path.Combine(_root, "recent"));
        File.WriteAllText(Path.Combine(_root, "recent", "a.hpr"), "hpr");
        var main = new WpfMain(history, new AppSettings(), TestApp.Data) { Background = BackgroundWork.Inline, ReplayPlayer = _server };
        var model = new Hearthpulse.App.Main.Match.MatchViewModel(main);
        model.Show(MatchPage.Load(game, store, CardDb.Empty, null));
        model.Frame = 3;
        model.SetReplay3D(ReplayShelf.Recent, "a.hpr");

        // The table first; the board takes the page at the step on screen.
        Assert.True(model.ShowReplay3D);
        Assert.False(model.Replay3DInline);
        Assert.True(model.ShowReplay2D);
        Assert.Null(model.Inline3D);

        // The head's "Watch in 3D" comes from any tab and gives way to the way back.
        Assert.Equal((true, false), (model.ShowWatch3D, model.ShowBackToTable));
        model.ShowDecks = true;
        model.Watch3D.Execute(null);
        Assert.Equal((true, false, true), (model.ShowReplay, model.ShowWatch3D, model.ShowBackToTable));
        Assert.False(model.ShowReplay2D);
        Assert.False(model.Replay2DInline);
        var board = Assert.IsType<WpfReplay3D>(model.Inline3D);
        Assert.Contains("step=3", board.Url.Query, StringComparison.Ordinal);
        Assert.True(board.ShowPlayer);

        // The page let go on step 5: the table shows it.
        board.ReportStep(5);
        Assert.Equal(5, model.Frame);

        // "Table": the page of this game stays open behind it, and the table takes the board's step.
        Assert.True(board.ReadPageMessage("""{"type":"hp-replay-step","step":2,"turn":1}"""));
        model.BackToTable.Execute(null);
        Assert.Equal((true, false), (model.ShowWatch3D, model.ShowBackToTable));
        Assert.Same(board, model.Inline3D);
        Assert.True(model.ShowReplay2D);
        Assert.False(model.ShowInline3D);
        Assert.Equal(2, model.Frame);

        // Another step on the table, then the board again: the same page is asked to go there (hp-replay-goto).
        var asked = new List<int>();
        board.GoToRequested += (_, step) => asked.Add(step);
        model.Frame = 4;
        model.Replay3DInline = true;
        Assert.Same(board, model.Inline3D);
        Assert.True(model.ShowInline3D);
        Assert.Equal([4], asked);
        Assert.Equal(4, board.CurrentStep);
        Assert.Contains("step=4", board.PageUrl.Query, StringComparison.Ordinal);

        // The page's next step wins over the one asked; the same step is not asked again.
        Assert.True(board.ReadPageMessage("""{"type":"hp-replay-step","step":1,"turn":1}"""));
        Assert.Equal(1, board.CurrentStep);
        board.GoTo(1);
        Assert.Equal([4], asked);

        // "Open in a window": the table at the board's step, and the page here let go.
        model.MoveInline3DToWindow();
        Assert.Equal(1, model.Frame);
        Assert.Null(model.Inline3D);
        Assert.False(model.Replay3DInline);
        Assert.True(model.ShowReplay2D);

        // The choice stays for the next game; a game the player cannot play shows the table.
        model.Replay3DInline = true;
        model.SetReplay3D(ReplayShelf.Imported, "c.hpr");
        Assert.False(model.Replay3DInline);
        Assert.Null(model.Inline3D);
        Assert.True(model.ShowReplay2D);
        model.SetReplay3D(ReplayShelf.Recent, "a.hpr");
        Assert.True(model.Replay3DInline);
        Assert.NotNull(model.Inline3D);

        // Another game's page letting go does not move this one.
        var old = model.Inline3D!;
        model.Clear();
        old.ReportStep(1);
        Assert.Null(model.Inline3D);
    }

    [Fact]
    public async Task The_board_and_the_table_show_the_same_step_both_ways_when_the_board_has_a_step_more()
    {
        Loc.Instance.SetLanguage(Loc.English);
        BuildPack();
        _assets = _pack;
        var history = TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));
        var store = new ReplayStore(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N")));
        var game = new GameRecord
        {
            Key = "replay3d-steps", StartedAt = new DateTime(2026, 12, 18, 13, 0, 0), EndedAt = new DateTime(2026, 12, 18, 13, 6, 0),
            Mode = "Ranked", GameType = "GT_RANKED", Format = "FT_STANDARD", Result = "Win", PlayerClass = "MAGE", OpponentClass = "WARRIOR", Turns = 3,
        };
        game = game with { Replay = store.Save(game.Key, ReplayFile.Write(new ReplayHeader(), MatchStepExportTests.ConstructedEvents)) };
        Directory.CreateDirectory(Path.Combine(_root, "recent"));
        File.WriteAllText(Path.Combine(_root, "recent", "a.hpr"), "hpr");
        var main = new WpfMain(history, new AppSettings(), TestApp.Data) { Background = BackgroundWork.Inline, ReplayPlayer = _server };
        var model = new Hearthpulse.App.Main.Match.MatchViewModel(main);
        var match = MatchPage.Load(game, store, CardDb.Empty, null);
        model.Show(match);

        // The board as the player reads the game: the table's turns, with one step more at the start of the first turn
        // (as the real game in the render, 63 steps on the board for the table's 62): every later step is one on.
        var frames = model.FrameMax + 1;
        var played = match.Turns.Where(t => !t.Mulligan).ToList();
        Assert.True(played.Count >= 2, "the game needs two turns");
        var turns = new List<string>();
        var next = 0;
        var shift = 0;
        foreach (var turn in match.Turns)
        {
            if (!turn.Mulligan)
            {
                shift = 1;
            }

            var last = turn.LastFrame + shift;
            turns.Add($$"""{"turn":{{turn.Number}},"firstStep":{{next}},"lastStep":{{last}},"kind":"{{(turn.Mulligan ? "start" : "turn")}}"}""");
            next = last + 1;
        }

        Assert.Equal(frames + 1, next);
        var ready = $$"""{"type":"hp-replay-ready","mode":"constructed","steps":{{frames + 1}},"turns":[{{string.Join(',', turns)}}]}""";

        // Table → 3D, first load: the page opens at the table's step as it is (its steps not known yet), and once it
        // tells them it is sent to the same moment, one on.
        var at = played[1].FirstFrame;
        model.Frame = at;
        model.SetReplay3D(ReplayShelf.Recent, "a.hpr");
        model.Replay3DInline = true;
        var board = Assert.IsType<WpfReplay3D>(model.Inline3D);
        Assert.Contains($"step={at}", board.Url.Query, StringComparison.Ordinal);
        var asked = new List<int>();
        board.GoToRequested += (_, step) => asked.Add(step);
        Assert.True(board.ReadPageMessage(ready));
        Assert.Equal([at + 1], asked);
        Assert.Equal(at + 1, board.CurrentStep);
        Assert.True(board.ReadPageMessage($$"""{"type":"hp-replay-step","step":{{at + 1}},"turn":2}"""));

        // 3D → table (hp-replay-step): the table shows the board's moment, one back.
        Assert.True(board.ReadPageMessage($$"""{"type":"hp-replay-step","step":{{at + 3}},"turn":2}"""));
        model.Replay2DInline = true;
        Assert.Equal(at + 2, model.Frame);

        // Table → 3D again (hp-replay-goto): one on.
        model.Frame = at + 1;
        model.Replay3DInline = true;
        Assert.Equal([at + 1, at + 2], asked);

        // The same ready again (Retry, a theme change) does not move a board that told its step.
        Assert.True(board.ReadPageMessage($$"""{"type":"hp-replay-step","step":{{at + 2}},"turn":2}"""));
        Assert.True(board.ReadPageMessage(ready));
        Assert.Equal([at + 1, at + 2], asked);

        // A window of this game opens at the board's own step straight away (its steps known now): nothing to fix after.
        model.Replay2DInline = true;
        model.Frame = at;
        var window = await model.Replay3DAsync();
        Assert.NotNull(window);
        Assert.Contains($"step={at + 1}", window.Url.Query, StringComparison.Ordinal);
        var windowAsked = new List<int>();
        window.GoToRequested += (_, step) => windowAsked.Add(step);
        Assert.True(window.ReadPageMessage(ready));
        Assert.Empty(windowAsked);

        // A page that told its step before its steps (an older order) is not moved.
        var told = (await model.Replay3DAsync())!;
        var toldAsked = new List<int>();
        told.GoToRequested += (_, step) => toldAsked.Add(step);
        Assert.True(told.ReadPageMessage("""{"type":"hp-replay-step","step":0,"turn":0}"""));
        Assert.True(told.ReadPageMessage(ready));
        Assert.Empty(toldAsked);
    }

    [Fact]
    public void Without_a_pack_or_the_site_the_table_stays_with_a_line_and_retry_opens_the_board()
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var history = TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));
        var store = new ReplayStore(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N")));
        var game = new GameRecord
        {
            Key = "replay3d-offline", StartedAt = new DateTime(2026, 12, 17, 12, 0, 0), EndedAt = new DateTime(2026, 12, 17, 12, 6, 0),
            Mode = "Ranked", GameType = "GT_RANKED", Format = "FT_STANDARD", Result = "Loss", PlayerClass = "PRIEST", OpponentClass = "WARLOCK", Turns = 3,
        };
        game = game with { Replay = store.Save(game.Key, ReplayFile.Write(new ReplayHeader(), MatchStepExportTests.ConstructedEvents)) };
        Directory.CreateDirectory(Path.Combine(_root, "recent"));
        File.WriteAllText(Path.Combine(_root, "recent", "a.hpr"), "hpr");
        var main = new WpfMain(history, new AppSettings(), TestApp.Data) { Background = BackgroundWork.Inline, ReplayPlayer = _server };
        var model = new Hearthpulse.App.Main.Match.MatchViewModel(main);
        model.Show(MatchPage.Load(game, store, CardDb.Empty, null));
        model.SetReplay3D(ReplayShelf.Recent, "a.hpr");

        // No pack on disk and this server has no site to ask: the table stays, the switch says so and offers "Retry".
        Assert.False(_server.UsesSitePack);
        model.Replay3DInline = true;
        Assert.True(model.Replay3DOffline);
        Assert.False(model.Replay3DInline);
        Assert.False(model.Replay3DPending);
        Assert.Null(model.Inline3D);
        Assert.True(model.ShowReplay2D);
        Assert.Equal(Loc.T("Replay3D.Offline"), model.Replay3DOfflineText);
        Assert.Contains("hearthpulse.net", model.Replay3DOfflineText, StringComparison.Ordinal);

        // "Table" turns the line off; the board chosen again asks again, and "Retry" too: still nothing, the line is back.
        model.Replay2DInline = true;
        Assert.False(model.Replay3DOffline);
        model.Replay3DInline = true;
        Assert.True(model.Replay3DOffline);
        model.RetryReplay3D.Execute(null);
        Assert.True(model.Replay3DOffline);
        Assert.Null(model.Inline3D);

        // A pack meanwhile: "Retry" opens the board at the table's step.
        BuildPack();
        _assets = _pack;
        model.Frame = 2;
        model.RetryReplay3D.Execute(null);
        Assert.False(model.Replay3DOffline);
        Assert.True(model.Replay3DInline);
        Assert.True(model.ShowInline3D);
        Assert.Equal(2, Assert.IsType<WpfReplay3D>(model.Inline3D).CurrentStep);
    }

    [Fact]
    public void The_board_keeps_its_own_keys_and_the_app_keeps_back_and_focus()
    {
        foreach (var key in new[] { System.Windows.Input.Key.Left, System.Windows.Input.Key.Right, System.Windows.Input.Key.Up, System.Windows.Input.Key.Down,
                     System.Windows.Input.Key.Home, System.Windows.Input.Key.End, System.Windows.Input.Key.PageUp, System.Windows.Input.Key.PageDown, System.Windows.Input.Key.Space })
        {
            Assert.True(Hearthpulse.App.Main.Match.PlayerWebView.IsPageKey(key, System.Windows.Input.ModifierKeys.None), key.ToString());
            Assert.True(Hearthpulse.App.Main.Match.PlayerWebView.IsPageKey(key, System.Windows.Input.ModifierKeys.Shift), key.ToString());
        }

        Assert.False(Hearthpulse.App.Main.Match.PlayerWebView.IsPageKey(System.Windows.Input.Key.Left, System.Windows.Input.ModifierKeys.Alt));
        Assert.False(Hearthpulse.App.Main.Match.PlayerWebView.IsPageKey(System.Windows.Input.Key.Right, System.Windows.Input.ModifierKeys.Control));
        Assert.False(Hearthpulse.App.Main.Match.PlayerWebView.IsPageKey(System.Windows.Input.Key.Escape, System.Windows.Input.ModifierKeys.None));
        Assert.False(Hearthpulse.App.Main.Match.PlayerWebView.IsPageKey(System.Windows.Input.Key.Tab, System.Windows.Input.ModifierKeys.Control));
        Assert.False(Hearthpulse.App.Main.Match.PlayerWebView.IsPageKey(System.Windows.Input.Key.Tab, System.Windows.Input.ModifierKeys.None));
    }

    [Fact]
    public void The_page_tells_each_step_and_turn_and_nothing_else_moves_them()
    {
        var steps = new List<int>();
        var wpf = new WpfReplay3D(_server, "a.hpr", "Rogue vs Mage", Page, ReplayPlayerState.Ready, null) { Left = steps.Add };
        var ava = new AvaReplay3D(_server, "a.hpr", "Rogue vs Mage", Page, ReplayPlayerState.Ready, null);
        Assert.Equal(-1, wpf.Step);

        // WebView2 gives the object as JSON; Avalonia's bridge the JSON text, maybe as a JSON string of it.
        Assert.True(wpf.ReadPageMessage("""{"type":"hp-replay-step","step":12,"turn":3}"""));
        Assert.True(ava.ReadPageMessage("\"{\\\"type\\\":\\\"hp-replay-step\\\",\\\"step\\\":7,\\\"turn\\\":2}\""));
        Assert.Equal((12, 3), (wpf.Step, wpf.Turn));
        Assert.Equal((7, 2), (ava.Step, ava.Turn));

        foreach (var bad in new[]
        {
            null, "", "nonsense", "[]", "42", "\"\"", """{"type":"hearthpulse-replay:state","state":"ready"}""",
            """{"type":"hp-replay-step","step":-1,"turn":0}""", """{"type":"hp-replay-step","step":1.5,"turn":0}""",
            """{"type":"hp-replay-step","step":"4","turn":0}""", """{"type":"hp-replay-step","step":4}""",
            """{"type":"hp-replay-step","step":4,"turn":99999}""", """{"type":"hp-replay-step","step":99999999,"turn":1}""",
            "{\"type\":\"hp-replay-step\",\"step\":4,\"turn\":1,\"pad\":\"" + new string('x', 300) + "\"}",
        })
        {
            Assert.False(wpf.ReadPageMessage(bad), bad);
        }

        Assert.Equal((12, 3), (wpf.Step, wpf.Turn));

        // The script read fails (-1) as the page goes: the last step told goes back to the table.
        wpf.ReportStep(-1);
        Assert.Equal([12], steps);
    }

    [Fact]
    public void Only_the_players_own_server_is_heard()
    {
        Assert.True(Hearthpulse.App.Main.Match.ReplayPlayerView.IsOurs("http://127.0.0.1:1/token/app.html?step=2", Page));
        Assert.False(Hearthpulse.App.Main.Match.ReplayPlayerView.IsOurs("http://127.0.0.1:2/token/app.html", Page));
        Assert.False(Hearthpulse.App.Main.Match.ReplayPlayerView.IsOurs("https://example.org/app.html", Page));
        Assert.False(Hearthpulse.App.Main.Match.ReplayPlayerView.IsOurs(null, Page));
        Assert.True(Hearthpulse.UI.Main.Match.ReplayPlayerView.IsOurs(new Uri("http://127.0.0.1:1/token/app.html"), Page));
        Assert.False(Hearthpulse.UI.Main.Match.ReplayPlayerView.IsOurs(new Uri("http://localhost:1/token/app.html"), Page));
        Assert.False(Hearthpulse.UI.Main.Match.ReplayPlayerView.IsOurs(null, Page));
    }

    [Fact]
    public void The_settings_card_keeps_a_pack_folder_refuses_another_and_forgets_it()
    {
        Loc.Instance.SetLanguage(Loc.English);
        var saved = 0;
        var settings = new AppSettings();
        var model = new WpfMain(TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db")), settings, TestApp.Data)
        {
            Background = BackgroundWork.Inline,
            SaveSettings = _ => saved++,
        };
        Assert.False(model.ShowReplayAssets);
        model.ReplayPlayer = _server;
        Assert.True(model.ShowReplayAssets);

        var notPack = Directory.CreateDirectory(Path.Combine(_root, "empty")).FullName;
        Assert.True(model.SetReplayAssetsDirAsync(notPack).IsCompletedSuccessfully);
        Assert.Equal(Loc.F("Settings.Replay3D.NotPack", notPack), model.ReplayAssetsStatus);
        Assert.Null(settings.ReplayAssetsDir);
        Assert.Equal(0, saved);

        BuildPack();
        Assert.True(model.SetReplayAssetsDirAsync(_pack).IsCompletedSuccessfully);
        Assert.Equal(_pack, settings.ReplayAssetsDir);
        Assert.Equal(Loc.F("Settings.Replay3D.Found", Path.GetFullPath(_pack)), model.ReplayAssetsStatus);
        Assert.True(model.ReplayAssetsChosen);
        Assert.Equal(1, saved);

        File.Delete(Path.Combine(_pack, ReplayPlayerFolders.PackIndex));
        model.RefreshReplayAssets();
        if (Environment.GetEnvironmentVariable("HP_ASSETS_DIR") is null)
        {
            // (A pack named by HP_ASSETS_DIR on this computer would be found instead.)
            Assert.Equal(Loc.F("Settings.Replay3D.ChosenMissing", _pack), model.ReplayAssetsStatus);
        }

        model.AutoReplayAssets.Execute(null);
        Assert.Null(settings.ReplayAssetsDir);
        Assert.False(model.ReplayAssetsChosen);
        Assert.Equal(2, saved);
    }

    [Fact]
    public void The_wpf_window_builds_with_the_notice_in_place_of_the_page() => OnSta(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Clear();
        app.Resources.MergedDictionaries.Add(ThemeEngine.Build(ThemePalette.Resolve("Frost", 0, 0, 1)));
        var model = new WpfReplay3D(_server, "a.hpr", "Rogue vs Mage", Page, ReplayPlayerState.NoAssets, null) { Background = BackgroundWork.Inline };

        var window = new WpfWindow(model);
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(1600, 900));
        content.Arrange(new Rect(0, 0, 1600, 900));
        content.UpdateLayout();

        Assert.Equal(model.Title, window.Title);
        Assert.Equal(960, window.MinWidth);
        Assert.Equal(600, window.MinHeight);
        Assert.Equal(Visibility.Collapsed, ((ContentControl)window.Player.FindName("WebHost")).Visibility);
        var command = (TextBox)window.Player.FindName("BuildCommandBox");
        Assert.Equal(Visibility.Visible, command.Visibility);
        Assert.True(command.IsReadOnly);
        Assert.Equal(model.BuildCommand, command.Text);
        Assert.Equal(Visibility.Visible, ((Button)window.Player.FindName("CheckAgainButton")).Visibility);
        var browser = (Button)window.Player.FindName("BrowserButton");
        Assert.Equal(Visibility.Collapsed, browser.Visibility);
        Assert.Equal(Loc.T("Replay3D.OpenInBrowser"), AutomationProperties.GetName(browser));

        // No web view on this computer: the same window offers the browser.
        model.WebViewMissing = true;
        BuildPack();
        _assets = _pack;
        model.CheckAgain.Execute(null);
        content.UpdateLayout();
        Assert.Equal(Visibility.Visible, browser.Visibility);
        Assert.Equal(Visibility.Collapsed, command.Visibility);
        window.Close();
    });

    private static void OnSta(Action check)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                check();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                Dispatcher.CurrentDispatcher.InvokeShutdown();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            throw new InvalidOperationException("3D replay window check failed", failure);
        }
    }
}
