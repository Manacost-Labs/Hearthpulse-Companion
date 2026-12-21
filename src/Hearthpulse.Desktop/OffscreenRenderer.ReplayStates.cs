using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Replay3D;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Match;

namespace Hearthpulse.Desktop;

/// <summary>
/// The Replay tab as the page's messages leave it (docs/replay-3d.md, "What the page tells"), as the WPF group draws it:
/// the card tooltip for a card on the table (<c>hp-replay-card</c>), the tab's load bar (<c>hp-replay-progress</c> before
/// <c>hp-replay-ready</c>) and the notice for a broken site pack (<c>hp-replay-error</c>, <c>pack-broken</c>, with
/// "Download again"); and the site pack's row in Settings → Data. The messages go to the model as the bridge carries them.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderReplayStatesAsync(
        Window main, HeadlessEdge edge, ReplayPlayerView inline, MatchViewModel page, Replay3DViewModel board, string folder, List<string> report)
    {
        page.Replay3DInline = true;
        await ShowReplayTabAsync(main);
        await ShowInEdgeAsync(edge, inline, board, main);

        // The card the pointer rests on: the app's tooltip at the board's left edge (a popup: drawn into the shot here).
        var card = CardOnTable(page.Step);
        board.ReadPageMessage($"{{\"type\":\"hp-replay-card\",\"cardId\":\"{card}\",\"zone\":\"board\",\"side\":\"friendly\"}}");
        await ShowReplayTabAsync(main);
        var shot = Path.Combine(folder, "replaytab-cardtip.png");
        await Save(main, shot);
        await LayEdgeAsync(edge, main, inline, shot);
        var tip = inline.CardTipShown;
        if (tip is not null)
        {
            LayCardTip(main, inline, tip, shot);
        }

        report.Add($"card tip: {card}, show: {board.ShowCardTip}, open: {tip is not null}, art: {inline.CardTipImage.Source is not null}");
        board.ReadPageMessage("{\"type\":\"hp-replay-card\",\"cardId\":null}");

        // The load: the page's parts as it tells them, before its turns (Retry with no error forgets them, as a new page).
        board.Retry.Execute(null);
        board.ReadPageMessage("{\"type\":\"hp-replay-progress\",\"loaded\":2,\"total\":5}");
        await ShowReplayTabAsync(main);
        shot = Path.Combine(folder, "replaytab-loading.png");
        await Save(main, shot);
        await LayEdgeAsync(edge, main, inline, shot);
        report.Add($"loading: bar {page.Inline3DLoading}, {page.Inline3DProgress:0.00}, tip {board.LoadTip}");

        // The site's pack broken: the notice in the page's place, with "Retry" and "Download again".
        board.Redownloadable = () => true;
        board.ReadPageMessage("{\"type\":\"hp-replay-error\",\"code\":\"pack-broken\",\"detail\":\"render check\"}");
        await ShowReplayTabAsync(main);
        await Save(main, Path.Combine(folder, "replaytab-pack-broken.png"));
        report.Add($"pack-broken: notice {board.ShowError}, download again {board.ShowRedownload}: {board.NoticeText}");
        board.Redownloadable = null;
        board.Retry.Execute(null);
    }

    /// <summary>
    /// The site not ready yet (hearthpulse.net/replay-assets/current.json answers 404, no pack on disk): a server over a
    /// site that answers 404 to everything stands in for the app's while the Replay tab chooses "3D board" at each width;
    /// the table stays with the line that the board comes later. The app's server is put back after.
    /// </summary>
    private static async Task RenderNotYetAsync(
        Window main, MainViewModel model, string gameKey, string? battlegroundsKey, double[] widths, int at, string folder, List<string> report)
    {
        var app = model.ReplayPlayer;
        var cache = Path.Combine(Path.GetTempPath(), "hp-render-notyet-" + Guid.NewGuid().ToString("N"));
        using var notYet = new NotYetSite();
        using var http = new HttpClient(notYet, disposeHandler: false);
        var site = new ReplaySitePack(http, cache);
        using var server = new ReplayPlayerServer(new ReplayPlayerSources(
            ReplayPlayerFolders.FindPlayer, () => null, Core.AppPaths.Replays, Core.AppPaths.SavedReplays, site));
        try
        {
            model.ReplayPlayer = server;
            foreach (var width in widths)
            {
                main.Width = width;
                if (!await model.OpenMatchPageAsync(gameKey))
                {
                    report.Add("not yet: the game did not open");
                    return;
                }

                var page = model.MatchPage;
                page.ShowReplay = true;
                page.Frame = at;
                page.Replay3DInline = true;
                await WaitAsync(() => page.Replay3DOffline, 30);
                await ShowReplayTabAsync(main);
                await Save(main, Path.Combine(folder, $"replaytab-{width:0}-notyet.png"));
                report.Add($"{width:0} px not yet: offline line {page.Replay3DOffline}, table {page.ShowReplay2D}, pending {page.Replay3DPending}, "
                           + $"site not published {server.SiteNotPublished}: {page.Replay3DOfflineText}");
                page.Replay3DInline = false;
                page.Back.Execute(null);
            }

            if (battlegroundsKey is not null)
            {
                await RenderNotYetBattlegroundsAsync(main, model, battlegroundsKey, server, folder, report);
            }

            var preload = await site.PreloadAsync(() => false);
            report.Add($"not yet: download ahead {preload}, state {site.Status.State}");
        }
        finally
        {
            model.ReplayPlayer = app;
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
    private static async Task RenderNotYetBattlegroundsAsync(
        Window main, MainViewModel model, string gameKey, ReplayPlayerServer server, string folder, List<string> report)
    {
        main.Width = 1000;
        if (!await model.OpenMatchPageAsync(gameKey))
        {
            report.Add("bg not yet: the game did not open");
            return;
        }

        var page = model.MatchPage;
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
        await WaitAsync(() => page.Replay3DOffline, 30);
        await ShowReplayTabAsync(main);
        await Save(main, Path.Combine(folder, "replaytab-bg-1000-notyet.png"));
        var badge = BoundsOf(main, Named<Control>(main, page.ShowRoundLink ? "RoundLink" : "FightBadge"));
        var line = BoundsOf(main, Named<Control>(main, "Replay3DOfflineLine"));
        var retry = BoundsOf(main, Named<Control>(main, "Replay3DRetry"));
        var overlap = (badge is { } b && ((line is { } l && b.Intersects(l)) || (retry is { } r && b.Intersects(r)))) || (line is { } l2 && retry is { } r2 && l2.Intersects(r2));
        report.Add($"bg 1000 px not yet: combat step {combat}, round link {page.ShowRoundLink}, badge {page.ShowFightBadge} \"{page.ReplayFight?.BadgeForecast} · {page.ReplayFight?.BadgeResult}\", "
                   + $"offline line {page.Replay3DOffline}, site not published {server.SiteNotPublished}, "
                   + $"badge {badge}, line {line}, retry {retry}, overlap {overlap}");
        page.Replay3DInline = false;
        page.Back.Execute(null);
    }

    private static Rect? BoundsOf(Window main, Control? control) =>
        control is { IsEffectivelyVisible: true } && control.TranslatePoint(default, main) is { } at ? new Rect(at, control.Bounds.Size) : null;

    /// <summary>hearthpulse.net before it publishes the pack: 404 for every file.</summary>
    private sealed class NotYetSite : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound) { RequestMessage = request });
    }

    /// <summary>A card on the table at the step (the bottom side's first, else the top's), else the bottom hero.</summary>
    private static string CardOnTable(MatchStepView? step) =>
        step is null ? "EX1_001"
        : step.Bottom.Board.Concat(step.Top.Board).FirstOrDefault(c => !string.IsNullOrEmpty(c.CardId))?.CardId ?? step.Bottom.HeroCardId;

    /// <summary>The tooltip's popup (a top level of its own, which the window's picture lacks) drawn where it stands.</summary>
    private static void LayCardTip(Window main, ReplayPlayerView inline, Control tip, string shot)
    {
        if (inline.WebHost.TranslatePoint(new Point(inline.CardTip.HorizontalOffset, inline.CardTip.VerticalOffset), main) is not { } at)
        {
            return;
        }

        using var saved = new Bitmap(shot);
        var scale = saved.PixelSize.Width / main.Bounds.Width;
        using var frame = new RenderTargetBitmap(saved.PixelSize);
        using (var context = frame.CreateDrawingContext())
        {
            context.DrawImage(saved, new Rect(0, 0, saved.PixelSize.Width, saved.PixelSize.Height));
            var size = tip.Bounds.Size;
            context.DrawRectangle(
                new VisualBrush(tip) { Stretch = Stretch.Fill, DestinationRect = new RelativeRect(0, 0, 1, 1, RelativeUnit.Relative) },
                null,
                new Rect(at.X * scale, at.Y * scale, size.Width * scale, size.Height * scale));
        }

        frame.Save(shot, new PngBitmapEncoderOptions());
        Console.WriteLine("laid the card tooltip into " + shot);
    }

    /// <summary>Settings → Data's row for the site's pack: not downloaded ("Download now") and downloading (its bar).</summary>
    private static async Task RenderPackRowAsync(Window main, MainViewModel model, string folder, List<string> report)
    {
        (string Tag, ReplayPackStatus Status)[] states =
        [
            ("idle", new ReplayPackStatus(ReplayPackState.NotDownloaded, 0, 0, null)),
            ("downloading", new ReplayPackStatus(ReplayPackState.Downloading, 31_000_000, 75_000_000, "render")),
            ("unavailable", new ReplayPackStatus(ReplayPackState.Unavailable, 0, 0, null)),
        ];
        foreach (var (tag, status) in states)
        {
            model.ShowPackForRender(status, status.State == ReplayPackState.Unavailable ? 0 : 31_000_000);
            await Task.Delay(300);
            Dispatcher.UIThread.RunJobs();
            if (Named<StackPanel>(main, "Replay3DPack") is { } row && Named<ScrollViewer>(main, "PageSettings") is { } settings
                && row.TranslatePoint(default, settings) is { } top)
            {
                settings.Offset = new Vector(0, Math.Max(0, settings.Offset.Y + top.Y - 160));
                Dispatcher.UIThread.RunJobs();
            }

            await Save(main, Path.Combine(folder, $"replaytab-pack-{tag}.png"));
            report.Add($"pack {tag}: {model.ReplayPackStateText} {model.ReplayPackSize}, download now {model.CanDownloadReplayPack}");
        }
    }
}
