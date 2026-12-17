using System.IO;
using System.Net.Http;
using Hearthpulse.App.Main.Match;
using Hearthpulse.Core;

namespace Hearthpulse.App;

public partial class App
{
    /// <summary>
    /// <c>HEARTHPULSE_RENDER_ONLY=replay3d</c> (docs/replay-3d.md): the newest replay's match page with its "3D replay"
    /// button, then its window: the window as WPF draws it (the notice, the top bar) and the web view's own picture of
    /// the page, plus <c>replay3d-server.txt</c> with what the local server answered for the page, the replay and the pack.
    /// </summary>
    private async Task RenderReplay3DAsync(string folder)
    {
        var report = new List<string> { $"player: {Core.Replay3D.ReplayPlayerFolders.FindPlayer() ?? "(none)"}", $"state: {_replayPlayer?.State.ToString() ?? "(no server)"}" };
        try
        {
            var game = _history.Recent(400).FirstOrDefault(g => g.Replay is not null && !g.IsBattlegrounds)
                ?? _history.Recent(400).FirstOrDefault(g => g.Replay is not null);
            if (game is null || !await _mainViewModel.OpenMatchPageAsync(game.Key))
            {
                report.Add("no game with a replay");
                return;
            }

            var page = _mainViewModel.MatchPage;
            page.Frame = page.FrameMax / 2;
            await Task.Delay(2500);
            _main.UpdateLayout();
            Save(_main, Path.Combine(folder, "replay3d-match.png"));
            report.Add($"game: {game.Key}, button: {page.ShowReplay3D}");
            if (await page.Replay3DAsync() is not { } replay)
            {
                report.Add("no window model");
                return;
            }

            report.Add($"url: {replay.Url}");
            await ProbeReplay3DAsync(replay.Url, report);
            var window = ReplayPlayerWindow.Open(replay, _main);
            window.ShowActivated = false;
            await Task.Delay(TimeSpan.FromSeconds(15));
            window.UpdateLayout();
            Save(window, Path.Combine(folder, "replay3d-window.png"));
            if (window.Web?.CoreWebView2 is { } web)
            {
                await using var picture = File.Create(Path.Combine(folder, "replay3d-page.png"));
                await web.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, picture);
                report.Add($"web view: {web.Environment.BrowserVersionString}, title: {web.DocumentTitle}");
            }
            else
            {
                report.Add($"no web view (notice: {replay.NoticeTitle})");
            }

            window.Close();

            // The board in the match page itself (the Replay tab's "3D board"): the page as WPF draws it, and the page's
            // own picture of the board.
            page.Replay3DInline = true;
            await Task.Delay(TimeSpan.FromSeconds(15));
            _main.UpdateLayout();
            Save(_main, Path.Combine(folder, "replay3d-inline.png"));
            report.Add($"inline: {page.Replay3DInline}, model: {page.Inline3D is not null}");
            if (_main.MatchDetails.FindName("Inline3D") is ReplayPlayerView { Web.CoreWebView2: { } inline } view)
            {
                await using var picture = File.Create(Path.Combine(folder, "replay3d-inline-page.png"));
                await inline.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, picture);
                report.Add($"inline view: {view.ActualWidth:0} x {view.ActualHeight:0}, step: {await ReplayPlayerView.StepOfAsync(view.Web!)}");
            }
            else
            {
                var found = _main.MatchDetails.FindName("Inline3D") as ReplayPlayerView;
                report.Add($"no inline web view (view: {found is not null}, loaded: {found?.IsLoaded}, context: {found?.DataContext?.GetType().Name}, web: {found?.Web is not null})");
            }

            page.Replay3DInline = false;
            page.Back.Execute(null);
        }
        finally
        {
            await File.WriteAllLinesAsync(Path.Combine(folder, "replay3d-server.txt"), report);
        }
    }

    /// <summary>The server's answers for the page, its replay file and the pack's index, by status code.</summary>
    private static async Task ProbeReplay3DAsync(Uri page, List<string> report)
    {
        using var client = new HttpClient();
        var query = System.Web.HttpUtility.ParseQueryString(page.Query);
        var probes = new[]
        {
            page,
            new Uri(page, query["src"] ?? string.Empty),
            new Uri(page, "replay-assets/current.json"),
            new Uri(page, "../wrong-token/app.html"),
        };
        foreach (var probe in probes)
        {
            using var response = await client.GetAsync(probe);
            report.Add($"{(int)response.StatusCode} {response.Content.Headers.ContentType} {response.Content.Headers.ContentLength} {probe.AbsolutePath}");
        }
    }
}
