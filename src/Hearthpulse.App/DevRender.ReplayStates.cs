using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearthpulse.App.Main.Match;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Replay3D;

namespace Hearthpulse.App;

public partial class App
{
    /// <summary>
    /// The Replay tab as the page's messages leave it (docs/replay-3d.md, "What the page tells"), told to the model as the
    /// page tells them: the card tooltip over the board for a card on the table (<c>hp-replay-card</c>), the tab's load bar
    /// (<c>hp-replay-progress</c> before <c>hp-replay-ready</c>) and the notice for a broken site pack
    /// (<c>hp-replay-error</c>, <c>pack-broken</c>, with "Download again"). The board is opened again after.
    /// </summary>
    private async Task RenderReplayStatesAsync(string folder, MatchViewModel page, List<string> report)
    {
        page.Replay3DInline = true;
        await InlineStepAsync(page, page.Inline3D?.CurrentStep ?? 0);
        if (page.Inline3D is not { } board || _main.MatchDetails.FindName("Inline3D") is not ReplayPlayerView view)
        {
            report.Add("states: no board");
            return;
        }

        // The card the pointer rests on: the app's tooltip at the board's left edge (a popup: drawn into the shot here).
        var card = CardOnTable(page.Step);
        board.ReadPageMessage($"{{\"type\":\"hp-replay-card\",\"cardId\":\"{card}\",\"zone\":\"board\",\"side\":\"friendly\"}}");
        await ShowReplayTabAsync();
        for (var waited = 0; waited < 10_000 && view.CardTipImage.Source is null; waited += 250)
        {
            await Task.Delay(250);
        }

        await Task.Delay(500);
        _main.UpdateLayout();
        var shot = Path.Combine(folder, "replaytab-cardtip.png");
        Save(_main, shot);
        await CompositeInline3DAsync(shot);
        var tip = view.CardTipShown;
        if (tip is not null)
        {
            LayCardTip(shot, view, tip);
        }

        report.Add($"card tip: {card}, open: {tip is not null}, art: {view.CardTipImage.Source is not null}");
        board.ReadPageMessage("{\"type\":\"hp-replay-card\",\"cardId\":null}");

        // The load: the page's parts as it tells them, before its turns (Retry with no error forgets them, as a new page).
        board.Retry.Execute(null);
        board.ReadPageMessage("{\"type\":\"hp-replay-progress\",\"loaded\":2,\"total\":5}");
        await ShowReplayTabAsync();
        shot = Path.Combine(folder, "replaytab-loading.png");
        Save(_main, shot);
        await CompositeInline3DAsync(shot);
        report.Add($"loading: bar {page.Inline3DLoading}, {page.Inline3DProgress:0.00}, tip {board.LoadTip}");

        // The site's pack broken: the notice in the page's place, with "Retry" and "Download again".
        board.Redownloadable = () => true;
        board.ReadPageMessage("{\"type\":\"hp-replay-error\",\"code\":\"pack-broken\",\"detail\":\"render check\"}");
        await ShowReplayTabAsync();
        Save(_main, Path.Combine(folder, "replaytab-pack-broken.png"));
        report.Add($"pack-broken: notice {board.ShowError}, download again {board.ShowRedownload}: {board.NoticeText}");
        board.Redownloadable = null;
        board.Retry.Execute(null);
    }

    /// <summary>
    /// The site not ready yet (hearthpulse.net/replay-assets/current.json answers 404, no pack on disk): a server over a
    /// site that answers 404 to everything stands in for the app's while the Replay tab chooses "3D board" at each width;
    /// the table stays with the line that the board comes later. The app's server is put back after.
    /// </summary>
    private async Task RenderNotYetAsync(string gameKey, string? battlegroundsKey, double[] widths, int at, string folder, List<string> report)
    {
        var app = _mainViewModel.ReplayPlayer;
        var cache = Path.Combine(Path.GetTempPath(), "hp-render-notyet-" + Guid.NewGuid().ToString("N"));
        using var notYet = new NotYetSite();
        using var http = new System.Net.Http.HttpClient(notYet, disposeHandler: false);
        var site = new ReplaySitePack(http, cache);
        using var server = new ReplayPlayerServer(new ReplayPlayerSources(
            ReplayPlayerFolders.FindPlayer, () => null, Core.AppPaths.Replays, Core.AppPaths.SavedReplays, site));
        try
        {
            _mainViewModel.ReplayPlayer = server;
            foreach (var width in widths)
            {
                _main.Width = width;
                if (!await _mainViewModel.OpenMatchPageAsync(gameKey))
                {
                    report.Add("not yet: the game did not open");
                    return;
                }

                var page = _mainViewModel.MatchPage;
                page.ShowReplay = true;
                page.Frame = at;
                page.Replay3DInline = true;
                for (var waited = 0; waited < 30_000 && !page.Replay3DOffline; waited += 250)
                {
                    await Task.Delay(250);
                }

                await ShowReplayTabAsync();
                Save(_main, Path.Combine(folder, $"replaytab-{width:0}-notyet.png"));
                report.Add($"{width:0} px not yet: offline line {page.Replay3DOffline}, table {page.ShowReplay2D}, pending {page.Replay3DPending}, "
                    + $"site not published {server.SiteNotPublished}: {page.Replay3DOfflineText}");
                page.Replay3DInline = false;
                page.Back.Execute(null);
            }

            if (battlegroundsKey is not null)
            {
                await RenderNotYetBattlegroundsAsync(battlegroundsKey, server, folder, report);
            }

            var preload = await site.PreloadAsync(() => false);
            report.Add($"not yet: download ahead {preload}, state {site.Status.State}");
        }
        finally
        {
            _mainViewModel.ReplayPlayer = app;
            try
            {
                Directory.Delete(cache, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// A Battlegrounds game at 1000 px with "3D board" chosen while the site has no pack: the tabs' row with the fight's
    /// forecast badge (on a combat step) above the switch row with the "comes later" line and "Retry"; the two rows must
    /// not run into each other.
    /// </summary>
    private async Task RenderNotYetBattlegroundsAsync(string gameKey, ReplayPlayerServer server, string folder, List<string> report)
    {
        _main.Width = 1000;
        if (!await _mainViewModel.OpenMatchPageAsync(gameKey))
        {
            report.Add("bg not yet: the game did not open");
            return;
        }

        var page = _mainViewModel.MatchPage;
        page.ShowReplay = true;
        page.Replay3DInline = false;
        var combat = -1;
        for (var frame = 0; frame <= page.FrameMax && combat < 0; frame++)
        {
            page.Frame = frame;
            combat = page.ShowFightBadge || page.ShowRoundLink ? frame : -1;
        }

        page.Frame = Math.Max(0, combat);
        page.Replay3DInline = true;
        for (var waited = 0; waited < 30_000 && !page.Replay3DOffline; waited += 250)
        {
            await Task.Delay(250);
        }

        await ShowReplayTabAsync();
        Save(_main, Path.Combine(folder, "replaytab-bg-1000-notyet.png"));
        var badge = _main.MatchDetails.FindName(page.ShowRoundLink ? "RoundLink" : "FightBadge") as FrameworkElement;
        var line = _main.MatchDetails.FindName("Replay3DOfflineLine") as FrameworkElement;
        var retry = _main.MatchDetails.FindName("Replay3DRetry") as FrameworkElement;
        report.Add($"bg 1000 px not yet: combat step {combat}, round link {page.ShowRoundLink}, badge {page.ShowFightBadge} \"{page.ReplayFight?.BadgeForecast} · {page.ReplayFight?.BadgeResult}\", "
            + $"offline line {page.Replay3DOffline}, site not published {server.SiteNotPublished}, "
            + $"badge {BoundsOf(badge)}, line {BoundsOf(line)}, retry {BoundsOf(retry)}, overlap {Overlaps(badge, line) || Overlaps(badge, retry) || Overlaps(line, retry)}");
        page.Replay3DInline = false;
        page.Back.Execute(null);
    }

    private Rect BoundsOf(FrameworkElement? element) =>
        element is { IsVisible: true } ? new Rect(element.TranslatePoint(default, _main), element.RenderSize) : Rect.Empty;

    private bool Overlaps(FrameworkElement? a, FrameworkElement? b) => BoundsOf(a) is { IsEmpty: false } x && BoundsOf(b) is { IsEmpty: false } y && x.IntersectsWith(y);

    /// <summary>hearthpulse.net before it publishes the pack: 404 for every file.</summary>
    private sealed class NotYetSite : System.Net.Http.HttpMessageHandler
    {
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.NotFound) { RequestMessage = request });
    }

    /// <summary>A card on the table at the step (the bottom side's first, else the top's), else the bottom hero.</summary>
    private static string CardOnTable(MatchStepView? step) =>
        step is null ? "EX1_001"
        : step.Bottom.Board.Concat(step.Top.Board).FirstOrDefault(c => !string.IsNullOrEmpty(c.CardId))?.CardId ?? step.Bottom.HeroCardId;

    /// <summary>The tooltip's popup (a window of its own, which the window's picture lacks) drawn where it stands.</summary>
    private void LayCardTip(string shot, ReplayPlayerView view, FrameworkElement tip)
    {
        var at = view.WebHost.TranslatePoint(new Point(view.CardTip.HorizontalOffset, view.CardTip.VerticalOffset), _main);
        BitmapFrame window;
        using (var saved = File.OpenRead(shot))
        {
            window = BitmapFrame.Create(saved, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(window, new Rect(0, 0, _main.ActualWidth, _main.ActualHeight));
            dc.DrawRectangle(new VisualBrush(tip), null, new Rect(at, tip.RenderSize));
        }

        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(_main.ActualWidth), (int)Math.Ceiling(_main.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(shot);
        encoder.Save(stream);
    }

    /// <summary>Settings → Data's row for the site's pack: not downloaded ("Download now") and downloading (its bar).</summary>
    private async Task RenderPackRowAsync(string folder, List<string> report)
    {
        (string Tag, ReplayPackStatus Status)[] states =
        [
            ("idle", new ReplayPackStatus(ReplayPackState.NotDownloaded, 0, 0, null)),
            ("downloading", new ReplayPackStatus(ReplayPackState.Downloading, 31_000_000, 75_000_000, "render")),
            ("unavailable", new ReplayPackStatus(ReplayPackState.Unavailable, 0, 0, null)),
        ];
        foreach (var (tag, status) in states)
        {
            _mainViewModel.ShowPackForRender(status, status.State == ReplayPackState.Unavailable ? 0 : 31_000_000);
            await Task.Delay(400);
            _main.UpdateLayout();
            if (Named<StackPanel>(_main, "Replay3DPack") is { } row && Named<ScrollViewer>(_main, "PageSettings") is { } settings)
            {
                settings.ScrollToVerticalOffset(settings.VerticalOffset + row.TranslatePoint(default, settings).Y - 160);
                await Task.Delay(400);
                _main.UpdateLayout();
            }

            Save(_main, Path.Combine(folder, $"replaytab-pack-{tag}.png"));
            report.Add($"pack {tag}: {_mainViewModel.ReplayPackStateText} {_mainViewModel.ReplayPackSize}, download now {_mainViewModel.CanDownloadReplayPack}");
        }
    }
}
