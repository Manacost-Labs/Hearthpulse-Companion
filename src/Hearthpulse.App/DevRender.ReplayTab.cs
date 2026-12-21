using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearthpulse.App.Main.Match;

namespace Hearthpulse.App;

public partial class App
{
    /// <summary>
    /// <c>HEARTHPULSE_RENDER_ONLY=replaytab</c> (docs/replay-3d.md): the Replay tab in the run's theme at 1000 and 1400 px
    /// wide (or <c>HEARTHPULSE_RENDER_WIDTH</c>; the window's minimum is lowered for it): the table on the game's first
    /// attack (the arrow faded under the step caption) and the 3D board at the same step; then a step chosen on the
    /// table and the board chosen again (<c>hp-replay-goto</c>), and the board stepped on by its own keys and the table
    /// chosen (<c>hp-replay-step</c>); the page's card tooltip, load bar and broken-pack notice
    /// (<see cref="RenderReplayStatesAsync"/>); last the pack's card in Settings → Data and the site pack's row
    /// (<see cref="RenderPackRowAsync"/>). <c>replaytab.txt</c> has the steps read
    /// back from the page.
    /// </summary>
    private async Task RenderReplayTabAsync(string folder)
    {
        var report = new List<string>
        {
            $"theme: {Environment.GetEnvironmentVariable("HEARTHPULSE_THEME") ?? "(saved)"}",
            $"player: {Core.Replay3D.ReplayPlayerFolders.FindPlayer() ?? "(none)"}",
            $"state: {_replayPlayer?.State.ToString() ?? "(no server)"}, site pack: {_replayPlayer?.UsesSitePack}",
        };
        var minWidth = _main.MinWidth;
        try
        {
            var game = _history.Recent(400).FirstOrDefault(g => g.Replay is not null && !g.IsBattlegrounds);
            if (game is null || !await _mainViewModel.OpenMatchPageAsync(game.Key))
            {
                report.Add("no Constructed game with a replay");
                return;
            }

            var page = _mainViewModel.MatchPage;
            var attack = page.FrameWhere(s => s is { IsAttack: true, ActorRef: not 0, TargetRef: not 0 });
            var at = attack >= 0 ? attack : page.FrameMax / 2;
            report.Add($"game: {game.Key}, steps: {page.FrameMax + 1}, attack step: {attack}, 3D button: {page.ShowReplay3D}");
            double[] widths = RenderWidth is { } one ? [one] : [1000, 1400];
            foreach (var width in widths)
            {
                _main.MinWidth = Math.Min(minWidth, width);
                _main.Width = width;
                var tag = $"replaytab-{width:0}";
                page.ShowReplay = true;
                page.Replay3DInline = false;
                page.Frame = at;
                await ShowReplayTabAsync();
                Save(_main, Path.Combine(folder, tag + "-table.png"));

                page.Replay3DInline = true;
                var step = await InlineStepAsync(page, at);
                await ShowReplayTabAsync();
                var shot = Path.Combine(folder, tag + "-3d.png");
                Save(_main, shot);
                await CompositeInline3DAsync(shot);
                var view = _main.MatchDetails.FindName("Inline3D") as ReplayPlayerView;
                var sizes = view?.Web is { CoreWebView2: not null } inPage
                    ? await inPage.ExecuteScriptAsync("(() => { const s = document.querySelector('.hp-stage')?.getBoundingClientRect();"
                        + " return innerWidth + 'x' + innerHeight + ' dpr ' + devicePixelRatio + ' stage ' + (s ? Math.round(s.width) + 'x' + Math.round(s.height) : '-'); })()")
                    : "(no page)";
                report.Add($"{width:0} px: table step {at}, board step {step} (the table's for it: {page.TableStep(step)}), offline line: {page.Replay3DOffline}, pending: {page.Replay3DPending}, "
                    + $"view {view?.ActualWidth:0} x {view?.ActualHeight:0}, page {sizes}");
            }

            if (page.ShowInline3D)
            {
                // Table → another step → 3D: the board goes there (hp-replay-goto on the page kept open).
                page.Replay3DInline = false;
                var target = Math.Min(page.FrameMax, at + 9);
                page.Frame = target;
                await ShowReplayTabAsync();
                var clock = Stopwatch.StartNew();
                page.Replay3DInline = true;
                var reached = await InlineStepAsync(page, target);
                report.Add($"goto: table step {target} → board step {reached} (the table's for it: {page.TableStep(reached)}) after {clock.ElapsedMilliseconds} ms (model {page.Inline3D?.Step})");
                await ShowReplayTabAsync();
                var shot = Path.Combine(folder, "replaytab-goto-3d.png");
                Save(_main, shot);
                await CompositeInline3DAsync(shot);

                // The board stepped by its own keys (→ three times) → table: the table takes the board's step.
                if (_main.MatchDetails.FindName("Inline3D") is ReplayPlayerView { Web: { CoreWebView2: not null } web })
                {
                    for (var i = 0; i < 3; i++)
                    {
                        await web.ExecuteScriptAsync("document.dispatchEvent(new KeyboardEvent('keydown', { key: 'ArrowRight', code: 'ArrowRight', bubbles: true }))");
                        await Task.Delay(700);
                    }

                    await Task.Delay(1500);
                    var board = await ReplayPlayerView.StepOfAsync(web);
                    page.Replay3DInline = false;
                    report.Add($"back: board step {board} (model {page.Inline3D?.Step}) → table step {page.Frame}");
                    await ShowReplayTabAsync();
                    Save(_main, Path.Combine(folder, "replaytab-goto-table.png"));
                }

                await RenderReplayStatesAsync(folder, page, report);
            }

            page.Replay3DInline = false;
            page.Back.Execute(null);
            await RenderNotYetAsync(game.Key, _history.Recent(400).FirstOrDefault(g => g.Replay is not null && g.IsBattlegrounds)?.Key, widths, at, folder, report);
            _main.Width = widths[^1];
            _main.ShowPage("Settings");
            _main.ShowSettingsTab("Data");
            await Task.Delay(500);
            _main.UpdateLayout();
            if (Named<System.Windows.Controls.Primitives.ToggleButton>(_main, "Replay3DMoreToggle") is { } more)
            {
                more.IsChecked = true;
            }

            if (Named<Border>(_main, "Replay3DCard") is { } card && Named<ScrollViewer>(_main, "PageSettings") is { } settings)
            {
                _main.UpdateLayout();
                settings.ScrollToVerticalOffset(settings.VerticalOffset + card.TranslatePoint(default, settings).Y - 24);
                await Task.Delay(800);
                _main.UpdateLayout();
                Save(_main, Path.Combine(folder, "replaytab-settings.png"));
                report.Add($"settings: {(Named<TextBlock>(_main, "Replay3DStatus")?.Text ?? "(no status)")}");
            }

            await RenderPackRowAsync(folder, report);
        }
        finally
        {
            _main.MinWidth = minWidth;
            foreach (var line in report)
            {
                Console.WriteLine("replaytab: " + line);
            }

            await File.WriteAllLinesAsync(Path.Combine(folder, "replaytab.txt"), report);
        }
    }

    /// <summary>The match page scrolled to the Replay tab's switch (the tabs just above it), laid out and drawn.</summary>
    private async Task ShowReplayTabAsync()
    {
        _main.ShowPage("History");
        await Task.Delay(1500);
        _main.UpdateLayout();
        if (_main.FindName("PageMatch") is ScrollViewer scroller && _main.MatchDetails.FindName("View2D") is FrameworkElement { IsVisible: true } segment)
        {
            scroller.ScrollToVerticalOffset(Math.Max(0, scroller.VerticalOffset + segment.TranslatePoint(default, scroller).Y - 64));
            await Task.Delay(600);
            _main.UpdateLayout();
        }
    }

    /// <summary>The board's step once the page shows the table's <paramref name="step"/> (the board's own for it, once the page told its steps) and has drawn it, or what it shows after 40 s; -1 without a page.</summary>
    private async Task<int> InlineStepAsync(Main.Match.MatchViewModel page, int step)
    {
        var shown = -1;
        for (var waited = 0; waited < 40_000; waited += 500)
        {
            await Task.Delay(500);
            if (page.Replay3DOffline)
            {
                return -1;
            }

            if (_main.MatchDetails.FindName("Inline3D") is ReplayPlayerView { Web: { CoreWebView2: not null } web })
            {
                shown = await ReplayPlayerView.StepOfAsync(web);
                if (shown == page.BoardStep(step))
                {
                    // The board's own animation of the step.
                    await Task.Delay(2500);
                    return shown;
                }
            }
        }

        return shown;
    }

    /// <summary>
    /// The inline page's own picture (<c>CapturePreviewAsync</c>: WebView2 is a window of its own, which
    /// <c>RenderTargetBitmap</c> does not draw) laid into <paramref name="shot"/> where it shows, within the page's viewport.
    /// </summary>
    private async Task CompositeInline3DAsync(string shot)
    {
        if (_main.MatchDetails.FindName("Inline3D") is not ReplayPlayerView { Web.CoreWebView2: { } core } view || view.ActualWidth <= 0)
        {
            Console.WriteLine(Path.GetFileName(shot) + ": no web view on screen (the page's notice, or no WebView2 runtime)");
            return;
        }

        using var picture = new MemoryStream();
        await core.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, picture);
        picture.Position = 0;
        var web = BitmapFrame.Create(picture, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var at = view.TranslatePoint(new Point(0, 0), _main);
        var clip = new Rect(0, 0, _main.ActualWidth, _main.ActualHeight);
        if (_main.FindName("PageMatch") is ScrollViewer scroller)
        {
            clip = new Rect(scroller.TranslatePoint(default, _main), new Size(scroller.ViewportWidth, scroller.ViewportHeight));
        }

        BitmapFrame window;
        using (var saved = File.OpenRead(shot))
        {
            window = BitmapFrame.Create(saved, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }

        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawImage(window, new Rect(0, 0, _main.ActualWidth, _main.ActualHeight));
            dc.PushClip(new RectangleGeometry(clip));
            dc.DrawImage(web, new Rect(at, new Size(view.ActualWidth, view.ActualHeight)));
            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(_main.ActualWidth), (int)Math.Ceiling(_main.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(shot);
        encoder.Save(stream);
    }
}
