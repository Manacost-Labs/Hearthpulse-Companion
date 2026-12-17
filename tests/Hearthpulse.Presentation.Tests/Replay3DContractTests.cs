using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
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
        Assert.Equal(Visibility.Collapsed, ((ContentControl)window.FindName("WebHost")).Visibility);
        var command = (TextBox)window.FindName("BuildCommandBox");
        Assert.Equal(Visibility.Visible, command.Visibility);
        Assert.True(command.IsReadOnly);
        Assert.Equal(model.BuildCommand, command.Text);
        Assert.Equal(Visibility.Visible, ((Button)window.FindName("CheckAgainButton")).Visibility);
        var browser = (Button)window.FindName("BrowserButton");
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
