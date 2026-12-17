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
        ];
        foreach (var (tag, status) in states)
        {
            _mainViewModel.ShowPackForRender(status, 31_000_000);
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
