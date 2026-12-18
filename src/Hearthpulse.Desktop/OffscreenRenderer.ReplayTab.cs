using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core.Replay3D;
using Hearthpulse.UI;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Match;

namespace Hearthpulse.Desktop;

/// <summary>
/// <c>HEARTHPULSE_RENDER_ONLY=replaytab</c> (docs/replay-3d.md): the Replay tab as the WPF group draws it. The headless
/// platform has no NativeWebView, so the 3D board is the same page (the address the view opens: <c>embed=app</c> and
/// the tokens read from this theme by <see cref="ReplayPlayerView.ThemeOf"/>) in headless Edge at the view's size, its
/// picture laid where the view is; the messages the view would send (<see cref="ReplayEmbed.MessageScript"/> through
/// InvokeScript) go to that page, and its <c>hp-replay-step</c> back to the model, as Avalonia's bridge carries them.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderReplayTabAsync(Window main, MainView view, AppHost host, string folder)
    {
        var report = new List<string>
        {
            $"theme: {Environment.GetEnvironmentVariable("HEARTHPULSE_THEME") ?? "(saved)"}",
            $"player: {ReplayPlayerFolders.FindPlayer() ?? "(none)"}",
            $"state: {host.Main.ReplayPlayer?.State.ToString() ?? "(no server)"}, site pack: {host.Main.ReplayPlayer?.UsesSitePack}",
            "3D board: the page in headless Edge (no NativeWebView in the headless app), laid where the view is",
        };
        var width0 = main.Width;
        HeadlessEdge? edge = null;
        try
        {
            var page = host.Main.MatchPage;
            var game = host.History.Recent(400).FirstOrDefault(g => g.Replay is not null && !g.IsBattlegrounds);
            if (game is null || !await host.Main.OpenMatchPageAsync(game.Key))
            {
                report.Add("no Constructed game with a replay");
                return;
            }

            view.ShowPage("History");
            var attack = page.FrameWhere(s => s is { IsAttack: true, ActorRef: not 0, TargetRef: not 0 });
            var at = attack >= 0 ? attack : page.FrameMax / 2;
            report.Add($"game: {game.Key}, steps: {page.FrameMax + 1}, attack step: {attack}, 3D button: {page.ShowReplay3D}");
            double[] widths = RenderWidth is { } one ? [one] : [1000, 1400];
            foreach (var width in widths)
            {
                main.Width = width;
                var tag = $"replaytab-{width:0}";
                page.ShowReplay = true;
                page.Replay3DInline = false;
                page.Frame = at;
                await ShowReplayTabAsync(main);
                await Save(main, Path.Combine(folder, tag + "-table.png"));

                page.Replay3DInline = true;
                await WaitAsync(() => page.Inline3D is not null || page.Replay3DOffline, 30);
                await ShowReplayTabAsync(main);
                var shot = Path.Combine(folder, tag + "-3d.png");
                if (page.Inline3D is not { } model || Named<ReplayPlayerView>(main, "Inline3D") is not { } inline)
                {
                    await Save(main, shot);
                    report.Add($"{width:0} px: table step {at}, no board (offline line: {page.Replay3DOffline})");
                    continue;
                }

                edge ??= await HeadlessEdge.StartAsync();
                if (edge is null)
                {
                    await Save(main, shot);
                    report.Add("no Edge to draw the page");
                    continue;
                }

                var step = await ShowInEdgeAsync(edge, inline, model, main);
                await ShowReplayTabAsync(main);
                await Save(main, shot);
                await LayEdgeAsync(edge, main, inline, shot);
                report.Add($"{width:0} px: table step {at}, board step {step} (the table's for it: {page.TableStep(step)}), view {inline.Bounds.Width:0} x {inline.Bounds.Height:0}");
                report.Add($"{width:0} px: hp-replay-ready {(edge.Ready ? "received" : "NOT received")} ({edge.Told} messages), "
                           + $"turns {page.Inline3DTurns.Count}, loading bar {page.Inline3DLoading}");
            }

            if (page.ShowInline3D && edge is not null && page.Inline3D is { } board && Named<ReplayPlayerView>(main, "Inline3D") is { } shown)
            {
                // Table → another step → 3D: the model asks the view for the step (hp-replay-goto through InvokeScript).
                var asked = -1;
                void OnGoTo(object? sender, int step)
                {
                    asked = step;
                    _ = edge.EvaluateAsync(ReplayEmbed.MessageScript(ReplayEmbed.GoToMessage(step)));
                }

                board.GoToRequested += OnGoTo;
                page.Replay3DInline = false;
                var target = Math.Min(page.FrameMax, at + 9);
                page.Frame = target;
                await ShowReplayTabAsync(main);
                var clock = Stopwatch.StartNew();
                page.Replay3DInline = true;
                var reached = await edge.StepAsync(page.BoardStep(target), 20);
                board.GoToRequested -= OnGoTo;
                report.Add($"goto: table step {target} → asked {asked} → board step {reached} (the table's for it: {page.TableStep(reached)}) after {clock.ElapsedMilliseconds} ms");
                await Task.Delay(2500);
                await ShowReplayTabAsync(main);
                var shot = Path.Combine(folder, "replaytab-goto-3d.png");
                await Save(main, shot);
                await LayEdgeAsync(edge, main, shown, shot);

                // The board's own keys (→ three times) and its hp-replay-step through the bridge → table at that step.
                await edge.PumpAsync();
                await edge.EvaluateAsync("window.__hpSteps = []");
                for (var i = 0; i < 3; i++)
                {
                    await edge.KeyAsync("ArrowRight", 39);
                    await Task.Delay(700);
                }

                await Task.Delay(1500);
                var steps = await edge.EvaluateAsync("JSON.stringify((window.__hpSteps || []).filter(m => m.includes('hp-replay-step')))");
                await edge.PumpAsync();
                var last = JsonSerializer.Deserialize<string[]>(steps ?? "[]")?.LastOrDefault();
                var read = board.ReadPageMessage(last);
                var onPage = await edge.EvaluateAsync(StepScript);
                page.Replay3DInline = false;
                report.Add($"back: board step {onPage}, last message {last ?? "(none)"} read: {read} → table step {page.Frame}");
                await ShowReplayTabAsync(main);
                await Save(main, Path.Combine(folder, "replaytab-goto-table.png"));
                await RenderReplayStatesAsync(main, edge, shown, page, board, folder, report);
            }

            page.Replay3DInline = false;
            page.Back.Execute(null);
            await RenderNotYetAsync(main, host.Main, game.Key, host.History.Recent(400).FirstOrDefault(g => g.Replay is not null && g.IsBattlegrounds)?.Key, widths, at, folder, report);
            main.Width = widths[^1];
            view.ShowPage("Settings");
            view.ShowSettingsTab("Data");
            await Task.Delay(300);
            Dispatcher.UIThread.RunJobs();
            if (Named<ToggleButton>(main, "Replay3DMoreToggle") is { } more)
            {
                more.IsChecked = true;
            }

            await Save(main, Path.Combine(folder, "replaytab-settings-top.png"));
            if (Named<Border>(main, "Replay3DCard") is { } card && Named<ScrollViewer>(main, "PageSettings") is { } settings
                && card.TranslatePoint(default, settings) is { } top)
            {
                settings.Offset = new Vector(0, Math.Max(0, settings.Offset.Y + top.Y - 24));
                await Save(main, Path.Combine(folder, "replaytab-settings.png"));
                report.Add($"settings: {Named<TextBlock>(main, "Replay3DStatus")?.Text ?? "(no status)"}");
            }

            await RenderPackRowAsync(main, host.Main, folder, report);
        }
        finally
        {
            main.Width = width0;
            if (edge is not null)
            {
                await edge.DisposeAsync();
            }

            foreach (var line in report)
            {
                Console.WriteLine("replaytab: " + line);
            }

            await File.WriteAllLinesAsync(Path.Combine(folder, "replaytab.txt"), report);
        }
    }

    private const string StepScript = "document.querySelector('.hp-player')?.dataset.step ?? ''";

    /// <summary>
    /// The view's page in Edge at the view's size: opened at the address the view opens, measured as the view measures it
    /// (<see cref="ReplayPlayerView.TakeChrome"/>, so the view takes its height) and sized again; the board's step.
    /// </summary>
    private static async Task<int> ShowInEdgeAsync(HeadlessEdge edge, ReplayPlayerView inline, Replay3DViewModel model, Window main)
    {
        var address = ReplayEmbed.Embedded(model.PageUrl, ReplayPlayerView.ThemeOf(inline));
        await edge.SizeAsync(inline.Bounds.Width, inline.Bounds.Height);
        edge.ReadInto(model.ReadPageMessage);

        // The model's hp-replay-goto (its step once the page tells its steps) to the page, as the view sends it.
        void OnGoTo(object? sender, int to) => _ = edge.EvaluateAsync(ReplayEmbed.MessageScript(ReplayEmbed.GoToMessage(to)));
        model.GoToRequested += OnGoTo;
        await edge.NavigateAsync(address);
        for (var waited = 0; !edge.Ready && waited < 30_000; waited += 250)
        {
            await Task.Delay(250);
            await edge.PumpAsync();
        }

        var step = await edge.StepAsync(model.CurrentStep, 40);
        model.GoToRequested -= OnGoTo;

        inline.TakeChrome(await edge.EvaluateAsync(ReplayEmbed.ChromeScript), inline.Bounds.Width);
        await ShowReplayTabAsync(main);
        await edge.SizeAsync(inline.Bounds.Width, inline.Bounds.Height);
        await Task.Delay(2500);
        return step;
    }

    /// <summary>Edge's picture of the page laid into <paramref name="shot"/> where the view is, within the page's viewport.</summary>
    private static async Task LayEdgeAsync(HeadlessEdge edge, Window main, ReplayPlayerView inline, string shot)
    {
        if (await edge.ScreenshotAsync() is not { } png || inline.TranslatePoint(default, main) is not { } at)
        {
            return;
        }

        using var saved = new Bitmap(shot);
        using var web = new Bitmap(new MemoryStream(png));
        var scale = saved.PixelSize.Width / main.Bounds.Width;
        var clip = new Rect(0, 0, main.Bounds.Width, main.Bounds.Height);
        if (Named<ScrollViewer>(main, "PageMatch") is { } scroller && scroller.TranslatePoint(default, main) is { } corner)
        {
            clip = new Rect(corner, scroller.Viewport);
        }

        using var frame = new RenderTargetBitmap(saved.PixelSize);
        using (var context = frame.CreateDrawingContext())
        {
            context.DrawImage(saved, new Rect(0, 0, saved.PixelSize.Width, saved.PixelSize.Height));
            using (context.PushClip(new Rect(clip.X * scale, clip.Y * scale, clip.Width * scale, clip.Height * scale)))
            {
                context.DrawImage(web, new Rect(at.X * scale, at.Y * scale, inline.Bounds.Width * scale, inline.Bounds.Height * scale));
            }
        }

        frame.Save(shot, new PngBitmapEncoderOptions());
        Console.WriteLine("laid the page into " + shot);
    }

    /// <summary>The match page scrolled to the Replay tab's switch (the tabs just above it), laid out and drawn.</summary>
    private static async Task ShowReplayTabAsync(Window main)
    {
        for (var i = 0; i < 6; i++)
        {
            await Task.Delay(250);
            Dispatcher.UIThread.RunJobs();
        }

        if (Named<ScrollViewer>(main, "PageMatch") is { } scroller && Named<RadioButton>(main, "View2D") is { IsEffectivelyVisible: true } segment
            && segment.TranslatePoint(default, scroller) is { } top)
        {
            scroller.Offset = new Vector(0, Math.Max(0, scroller.Offset.Y + top.Y - 64));
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }

    private static async Task WaitAsync(Func<bool> done, int seconds)
    {
        for (var waited = 0; waited < seconds * 1000 && !done(); waited += 250)
        {
            await Task.Delay(250);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static T? Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name);

    /// <summary>
    /// Microsoft Edge without a window (<c>--headless=new</c>, WebGL in SwiftShader), driven over the DevTools protocol:
    /// size, open, run a script, press a key, take a picture. Render check only.
    /// </summary>
    private sealed class HeadlessEdge : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly ClientWebSocket _socket;
        private readonly string _profile;
        private int _id;

        private HeadlessEdge(Process process, ClientWebSocket socket, string profile)
        {
            _process = process;
            _socket = socket;
            _profile = profile;
        }

        public static async Task<HeadlessEdge?> StartAsync()
        {
            var exe = new[]
            {
                Environment.GetEnvironmentVariable("HEARTHPULSE_RENDER_EDGE"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "Edge", "Application", "msedge.exe"),
            }.FirstOrDefault(File.Exists);
            if (exe is null)
            {
                return null;
            }

            int port;
            using (var listener = new TcpListener(IPAddress.Loopback, 0))
            {
                listener.Start();
                port = ((IPEndPoint)listener.LocalEndpoint).Port;
                listener.Stop();
            }
            var profile = Path.Combine(Path.GetTempPath(), "hp-render-edge-" + Guid.NewGuid().ToString("N"));
            var start = new ProcessStartInfo(exe)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            };
            foreach (var arg in new[]
                     {
                         "--headless=new", "--use-angle=swiftshader", "--enable-unsafe-swiftshader", "--hide-scrollbars", "--mute-audio",
                         "--no-first-run", "--no-default-browser-check", "--remote-debugging-port=" + port.ToString(System.Globalization.CultureInfo.InvariantCulture), "--user-data-dir=" + profile,
                         "--window-size=1280,800", "about:blank",
                     })
            {
                start.ArgumentList.Add(arg);
            }

            var process = Process.Start(start)!;
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            using var http = new HttpClient();
            for (var tries = 0; tries < 60; tries++)
            {
                await Task.Delay(250);
                try
                {
                    using var list = JsonDocument.Parse(await http.GetStringAsync($"http://127.0.0.1:{port}/json/list"));
                    var target = list.RootElement.EnumerateArray().FirstOrDefault(t => t.GetProperty("type").GetString() == "page");
                    if (target.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    var socket = new ClientWebSocket();
                    socket.Options.KeepAliveInterval = TimeSpan.Zero;
                    await socket.ConnectAsync(new Uri(target.GetProperty("webSocketDebuggerUrl").GetString()!), CancellationToken.None);
#pragma warning disable CA2000 // The caller disposes it.
                    var edge = new HeadlessEdge(process, socket, profile);
#pragma warning restore CA2000
                    await edge.SendAsync("Page.enable", new { });
                    // Avalonia's bridge as the page looks for it (window.external.invokeCSharpAction), there before the
                    // page's own scripts run: its messages wait in a queue that PumpAsync hands to the model.
                    await edge.SendAsync("Page.addScriptToEvaluateOnNewDocument", new { source = BridgeScript });
                    return edge;
                }
                catch (Exception ex) when (ex is HttpRequestException or WebSocketException or JsonException or KeyNotFoundException)
                {
                    // Not listening yet.
                }
            }

            process.Kill(entireProcessTree: true);
            return null;
        }

        private const string BridgeScript =
            "window.__hpQueue = []; try { window.external.invokeCSharpAction = m => { window.__hpQueue.push(m); if (window.__hpSteps) window.__hpSteps.push(m); }; } catch (e) { }";

        /// <summary>Where the page's messages go (the model's <c>ReadPageMessage</c>, as the view's bridge hands them).</summary>
        public Func<string?, bool>? Reader { get; set; }

        /// <summary>The page told <c>hp-replay-ready</c> since <see cref="Reader"/> was set.</summary>
        public bool Ready { get; private set; }

        /// <summary>How many messages the page told since <see cref="Reader"/> was set.</summary>
        public int Told { get; private set; }

        /// <summary>A new page for <paramref name="reader"/>: what it tells goes there.</summary>
        public void ReadInto(Func<string?, bool> reader)
        {
            Reader = reader;
            Ready = false;
            Told = 0;
        }

        /// <summary>The page's messages since the last pump, handed to <see cref="Reader"/> on the UI thread in order.</summary>
        public async Task PumpAsync()
        {
            var queued = await EvaluateAsync("JSON.stringify((window.__hpQueue || []).splice(0))");
            string[]? messages;
            try
            {
                messages = JsonSerializer.Deserialize<string[]>(queued ?? "[]");
            }
            catch (JsonException)
            {
                return;
            }

            foreach (var message in messages ?? [])
            {
                Told++;
                Ready |= message.Contains("\"hp-replay-ready\"", StringComparison.Ordinal);
                Reader?.Invoke(message);
            }

            Dispatcher.UIThread.RunJobs();
        }

        public Task SizeAsync(double width, double height) =>
            SendAsync("Emulation.setDeviceMetricsOverride", new { width = (int)Math.Round(width), height = (int)Math.Round(height), deviceScaleFactor = 1, mobile = false });

        public async Task NavigateAsync(Uri address)
        {
            await SendAsync("Page.navigate", new { url = address.ToString() });
            for (var waited = 0; waited < 20_000; waited += 250)
            {
                await Task.Delay(250);
                if (await EvaluateAsync("document.readyState") == "complete")
                {
                    return;
                }
            }
        }

        /// <summary>The page's step once it is <paramref name="step"/>, or the last one read after <paramref name="seconds"/>.</summary>
        public async Task<int> StepAsync(int step, int seconds)
        {
            var shown = -1;
            for (var waited = 0; waited < seconds * 1000; waited += 250)
            {
                await Task.Delay(250);
                await PumpAsync();
                shown = int.TryParse(await EvaluateAsync(StepScript), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var read) ? read : -1;
                if (shown == step)
                {
                    break;
                }
            }

            return shown;
        }

        /// <summary>A script's value as text (a string as it is, anything else as JSON), null on an error.</summary>
        public async Task<string?> EvaluateAsync(string script)
        {
            var result = await SendAsync("Runtime.evaluate", new { expression = script, returnByValue = true, awaitPromise = true });
            if (result is not { } r || !r.TryGetProperty("result", out var value) || r.TryGetProperty("exceptionDetails", out _))
            {
                return null;
            }

            return value.TryGetProperty("value", out var v) ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText() : null;
        }

        /// <summary>A key pressed in the page, as the user's (trusted) key.</summary>
        public async Task KeyAsync(string key, int code)
        {
            foreach (var type in new[] { "keyDown", "keyUp" })
            {
                await SendAsync("Input.dispatchKeyEvent", new { type, key, code = key, windowsVirtualKeyCode = code, nativeVirtualKeyCode = code });
            }
        }

        public async Task<byte[]?> ScreenshotAsync() =>
            await SendAsync("Page.captureScreenshot", new { format = "png" }) is { } r && r.TryGetProperty("data", out var data)
                ? Convert.FromBase64String(data.GetString()!)
                : null;

        private async Task<JsonElement?> SendAsync(string method, object parameters)
        {
            var id = ++_id;
            var request = JsonSerializer.SerializeToUtf8Bytes(new { id, method, @params = parameters });
            await _socket.SendAsync(request, WebSocketMessageType.Text, true, CancellationToken.None);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            var buffer = new byte[1 << 16];
            while (true)
            {
                using var message = new MemoryStream();
                WebSocketReceiveResult received;
                do
                {
                    received = await _socket.ReceiveAsync(buffer, timeout.Token);
                    await message.WriteAsync(buffer.AsMemory(0, received.Count), timeout.Token);
                }
                while (!received.EndOfMessage);

                using var reply = JsonDocument.Parse(message.ToArray());
                if (reply.RootElement.TryGetProperty("id", out var replyId) && replyId.GetInt32() == id)
                {
                    return reply.RootElement.TryGetProperty("result", out var result) ? result.Clone() : null;
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await _socket.CloseAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
            }
            catch (WebSocketException)
            {
            }

            _socket.Dispose();
            try
            {
                _process.Kill(entireProcessTree: true);
                await _process.WaitForExitAsync();
            }
            catch (InvalidOperationException)
            {
            }

            _process.Dispose();
            try
            {
                Directory.Delete(_profile, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
