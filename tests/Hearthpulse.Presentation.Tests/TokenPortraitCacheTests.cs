using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Avalonia.Threading;
using Hearthpulse.Core.Battlegrounds;
using AvaPortraits = Hearthpulse.UI.Overlay.TokenPortraits;
using AvaToken = Hearthpulse.UI.Overlay.MinionToken;
using WpfPortraits = Hearthpulse.App.Overlay.TokenPortraits;
using WpfToken = Hearthpulse.App.Overlay.MinionToken;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The token's composed portraits (AC11, AC12 of TASK-2026-12-05-bg-board-tokens), in both UIs: one composition per card
/// and frame however often it is drawn, at most 128 kept, 2 pixels a unit over the slot's box only, cut to the slot; a token
/// whose art is not in memory fills the slot with Surface4 and draws the portrait by itself once the art arrives. The
/// arrival tests stand in for CardArt through MinionToken.ArtInMemory / ArtArrival, for their own card ids only.
/// </summary>
[Collection(nameof(TokenPortraitCacheTests))]
public sealed class TokenPortraitCacheTests
{
    private const int Red = unchecked((int)0xFFE02020);

    [Fact]
    public void Wpf_composes_a_portrait_once_and_keeps_128() => WpfThread.RunThemed(() =>
    {
        WpfPortraits.Clear();
        var art = WpfArt();
        var first = WpfPortraits.For("CACHE_A", golden: false, art);
        for (var draw = 0; draw < 49; draw++)
        {
            Assert.Same(first, WpfPortraits.For("CACHE_A", golden: false, art));
        }

        Assert.Equal(1, WpfPortraits.Builds);
        // The golden frame is its own entry.
        _ = WpfPortraits.For("CACHE_A", golden: true, art);
        Assert.Equal(2, WpfPortraits.Builds);

        var composed = (BitmapSource)((ImageDrawing)((DrawingGroup)first).Children.Single()).ImageSource;
        var box = Hearthpulse.App.Overlay.TokenGeometry.PortraitBox(golden: false);
        Assert.Equal(((int)Math.Ceiling(box.Width * 2), (int)Math.Ceiling(box.Height * 2)), (composed.PixelWidth, composed.PixelHeight));
        Assert.Equal(new Rect(box.X, box.Y, box.Width, box.Height), ((ImageDrawing)((DrawingGroup)first).Children.Single()).Rect);
        // Cut to the slot: the box's corner is outside the frame's oval, its middle is art.
        Assert.Equal(0, WpfPixel(composed, 1, 1) >>> 24);
        Assert.Equal(Red, WpfPixel(composed, composed.PixelWidth / 2, composed.PixelHeight / 2));

        WpfPortraits.Clear();
        for (var card = 0; card < 129; card++)
        {
            _ = WpfPortraits.For($"CACHE_{card}", golden: false, art);
        }

        Assert.Equal((128, 129), (WpfPortraits.Count, WpfPortraits.Builds));
        Assert.False(WpfPortraits.TryGet("CACHE_0", golden: false, out _));
        Assert.True(WpfPortraits.TryGet("CACHE_1", golden: false, out _));
        Assert.True(WpfPortraits.TryGet("CACHE_128", golden: false, out _));
        WpfPortraits.Clear();
    });

    [Fact]
    public void Avalonia_composes_a_portrait_once_and_keeps_128() => AvaloniaSkia.Run(() =>
    {
        AvaPortraits.Clear();
        using var art = AvaArt();
        var first = AvaPortraits.For("CACHE_A", golden: false, art);
        for (var draw = 0; draw < 49; draw++)
        {
            Assert.Same(first, AvaPortraits.For("CACHE_A", golden: false, art));
        }

        Assert.Equal(1, AvaPortraits.Builds);
        _ = AvaPortraits.For("CACHE_A", golden: true, art);
        Assert.Equal(2, AvaPortraits.Builds);

        var box = Hearthpulse.UI.Overlay.TokenGeometry.PortraitBox(golden: false);
        Assert.Equal(new Avalonia.PixelSize((int)Math.Ceiling(box.Width * 2), (int)Math.Ceiling(box.Height * 2)), first.PixelSize);
        var composed = Decoded(first);
        Assert.Equal(0, WpfPixel(composed, 1, 1) >>> 24);
        Assert.Equal(Red, WpfPixel(composed, composed.PixelWidth / 2, composed.PixelHeight / 2));

        // The first portrait is on screen in a token when 128 others push it out: it is disposed after the pass, and the
        // frame drawn with it is composed again (a backdrop under it changes) without touching the freed surface.
        AvaPortraits.Clear();
        var inMemory = AvaToken.ArtInMemory;
        AvaToken.ArtInMemory = id => id.StartsWith("CACHE_", StringComparison.Ordinal) ? art : inMemory(id);
        var backdrop = new Avalonia.Controls.Border { Background = Avalonia.Media.Brushes.Black };
        var window = Window(backdrop, new AvaToken { Face = new MinionFace("CACHE_0", 3, 2, false) });
        try
        {
            _ = Frame(window);
            for (var card = 1; card < 129; card++)
            {
                _ = AvaPortraits.For($"CACHE_{card}", golden: false, art);
            }

            Dispatcher.UIThread.RunJobs();
            Assert.Equal((128, 129, 1), (AvaPortraits.Count, AvaPortraits.Builds, AvaPortraits.Released));
            Assert.False(AvaPortraits.TryGet("CACHE_0", golden: false, out _));
            Assert.True(AvaPortraits.TryGet("CACHE_1", golden: false, out _));
            Assert.True(AvaPortraits.TryGet("CACHE_128", golden: false, out _));
            backdrop.Background = Avalonia.Media.Brushes.DarkSlateGray;
            Assert.Equal(Red, WpfPixel(Frame(window), 44, 62));
        }
        finally
        {
            window.Close();
            AvaToken.ArtInMemory = inMemory;
            Dispatcher.UIThread.RunJobs();
            AvaPortraits.Clear();
        }
    });

    private static readonly MinionFace NoArt = new("CACHE_NOART", 3, 2, false) { Marks = FaceMarks.Taunt };

    /// <summary>
    /// AC12: no art in memory, the slot is Surface4 under the frame, the frame and the attack gem drawn as ever; once the
    /// portrait is composed the same token draws it in the slot.
    /// </summary>
    [Fact]
    public void Wpf_token_without_art_fills_the_slot_and_draws_the_portrait_once_composed() => WpfThread.RunThemed(() =>
    {
        WpfPortraits.Clear();
        var token = new Hearthpulse.App.Overlay.MinionToken { Face = NoArt };
        var host = new System.Windows.Controls.Border { Child = token };
        host.Measure(new Size(88, 120));
        host.Arrange(new Rect(0, 0, 88, 120));
        BitmapSource Drawn()
        {
            token.InvalidateVisual();
            host.UpdateLayout();
            var bitmap = new RenderTargetBitmap(88, 120, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(token);
            return bitmap;
        }

        var surface = ((SolidColorBrush)Application.Current.FindResource("Surface4")).Color;
        var empty = Drawn();
        Assert.Equal(Argb(surface), WpfPixel(empty, 44, 62));
        Assert.True(WpfPixel(empty, 13, 62) >>> 24 >= 200);
        Assert.Equal(0, WpfPixel(empty, 1, 1) >>> 24);

        _ = WpfPortraits.For(NoArt.CardId, golden: false, WpfArt());
        Assert.Equal(Red, WpfPixel(Drawn(), 44, 62));
        WpfPortraits.Clear();
    });

    // Check the compositor (overlay) and the immediate 2x bitmap (ShareWindow.Encode) without a cached portrait.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Avalonia_missing_art_keeps_the_slot_and_both_numbers(bool export, bool golden) => AvaloniaSkia.Run(() =>
    {
        AvaPortraits.Clear();
        var face = new MinionFace("CACHE_EMPTY", 8, 8, golden) { Marks = FaceMarks.Venomous };
        var token = new AvaToken { Face = face, Height = export ? 144 : 120, Width = export ? 106 : 88 };
        var parent = new Avalonia.Controls.Canvas { Children = { token } };
        Avalonia.Controls.Canvas.SetLeft(token, 32);
        Avalonia.Controls.Canvas.SetTop(token, 24);
        var window = new Avalonia.Controls.Window { Width = 200, Height = 200, Content = parent };
        var (inMemory, arrival) = (AvaToken.ArtInMemory, AvaToken.ArtArrival);
        AvaToken.ArtInMemory = id => id == face.CardId ? null : inMemory(id);
        AvaToken.ArtArrival = id => id == face.CardId ? Task.FromResult<Avalonia.Media.Imaging.Bitmap?>(null) : arrival(id);
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(400, 400), new Avalonia.Vector(192, 192));
            if (export) bitmap.Render(parent);
            var frame = export ? Decoded(bitmap) : Frame(window);
            var pixels = new int[frame.PixelWidth * frame.PixelHeight];
            new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, frame.PixelWidth * 4, 0);
            var zoom = export ? 2 : 1;
            var scale = token.Height / 120 * zoom;
            int Pixel(int x, int y) => pixels[((24 * zoom) + (int)(y * scale)) * frame.PixelWidth + (32 * zoom) + (int)(x * scale)];
            bool HasWhiteNumber(int x) => Enumerable.Range(x - 5, 11).Any(i =>
                Enumerable.Range(85, 10).Any(j => (Pixel(i, j) & 0x00FFFFFF) == 0x00FFFFFF));

            Assert.True(HasWhiteNumber(23), "Attack number");
            Assert.True(HasWhiteNumber(66), "Health number");
            Assert.True(((Pixel(67, 79) >> 16) & 255) > 90, "Red health drop");
            Assert.True(((Pixel(44, 113) >> 8) & 255) > 90, "Green venom vial");
            var surface = (Avalonia.Media.ISolidColorBrush)Hearthpulse.UI.Infrastructure.ThemeBrushes.Get("Surface4");
            var fill = unchecked((int)surface.Color.ToUInt32());
            Assert.Equal(fill, Pixel(24, 62));
            Assert.Equal(fill, Pixel(64, 62));
            Assert.Equal(fill, Pixel(44, 88));
            Assert.NotEqual(fill, Pixel(18, 27));
        }
        finally
        {
            window.Close();
            (AvaToken.ArtInMemory, AvaToken.ArtArrival) = (inMemory, arrival);
            AvaPortraits.Clear();
        }
    });

    [Fact]
    public void Avalonia_token_without_art_fills_the_slot_and_draws_the_portrait_once_composed() => AvaloniaSkia.Run(() =>
    {
        AvaPortraits.Clear();
        var token = new Hearthpulse.UI.Overlay.MinionToken { Face = NoArt };
        var window = new Avalonia.Controls.Window { Width = 200, Height = 200, Content = new Avalonia.Controls.Panel
        {
            Width = 88,
            Height = 120,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
            Children = { token },
        },
        };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            BitmapSource Drawn()
            {
                using var bitmap = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize(88, 120));
                bitmap.Render(token);
                return Decoded(bitmap);
            }

            var surface = (Avalonia.Media.ISolidColorBrush)Hearthpulse.UI.Infrastructure.ThemeBrushes.Get("Surface4");
            var empty = Drawn();
            Assert.Equal(unchecked((int)surface.Color.ToUInt32()), WpfPixel(empty, 44, 62));
            Assert.True(WpfPixel(empty, 13, 62) >>> 24 >= 200);
            Assert.Equal(0, WpfPixel(empty, 1, 1) >>> 24);

            using var art = AvaArt();
            _ = AvaPortraits.For(NoArt.CardId, golden: false, art);
            Assert.Equal(Red, WpfPixel(Drawn(), 44, 62));
        }
        finally
        {
            window.Close();
            AvaPortraits.Clear();
        }
    });

    /// <summary>
    /// AC12, Q1 / M1: a token whose art is not in memory draws Surface4, and draws the art by itself when it comes in,
    /// both when the load has already ended (the task completes inside the draw that asked for it) and when it ends
    /// later. The redraw goes through the dispatcher: called inside the draw, Avalonia refuses it and the slot stays empty.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Wpf_token_draws_its_art_by_itself_once_it_arrives(bool atOnce) => WpfThread.RunThemed(() =>
    {
        WpfPortraits.Clear();
        var art = WpfArt();
        var cardId = "ARRIVE_" + Guid.NewGuid().ToString("N");
        var arrived = false;
        var later = new TaskCompletionSource<ImageSource?>();
        var (inMemory, arrival) = (WpfToken.ArtInMemory, WpfToken.ArtArrival);
        WpfToken.ArtInMemory = id => id != cardId ? inMemory(id) : arrived ? art : null;
        WpfToken.ArtArrival = id =>
        {
            if (id != cardId)
            {
                return arrival(id);
            }

            arrived |= atOnce;
            return atOnce ? Task.FromResult<ImageSource?>(art) : later.Task;
        };
        try
        {
            var token = new WpfToken { Face = new MinionFace(cardId, 3, 2, false) };
            var host = new System.Windows.Controls.Border { Child = token };
            host.Measure(new Size(88, 120));
            host.Arrange(new Rect(0, 0, 88, 120));
            var surface = ((SolidColorBrush)Application.Current.FindResource("Surface4")).Color;
            Assert.Equal(Argb(surface), WpfPixel(Snapshot(token), 44, 62));

            if (!atOnce)
            {
                arrived = true;
                later.SetResult(art);
            }

            PumpUntil(() => WpfPortraits.Builds > 0, Pump);
            host.UpdateLayout();
            Assert.Equal(Red, WpfPixel(Snapshot(token), 44, 62));
            Assert.Equal(1, WpfPortraits.Builds);
        }
        finally
        {
            (WpfToken.ArtInMemory, WpfToken.ArtArrival) = (inMemory, arrival);
            WpfPortraits.Clear();
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Avalonia_token_draws_its_art_by_itself_once_it_arrives(bool atOnce) => AvaloniaSkia.Run(() =>
    {
        AvaPortraits.Clear();
        using var art = AvaArt();
        var cardId = "ARRIVE_" + Guid.NewGuid().ToString("N");
        var arrived = false;
        var later = new TaskCompletionSource<Avalonia.Media.Imaging.Bitmap?>();
        var (inMemory, arrival) = (AvaToken.ArtInMemory, AvaToken.ArtArrival);
        AvaToken.ArtInMemory = id => id != cardId ? inMemory(id) : arrived ? art : null;
        AvaToken.ArtArrival = id =>
        {
            if (id != cardId)
            {
                return arrival(id);
            }

            arrived |= atOnce;
            return atOnce ? Task.FromResult<Avalonia.Media.Imaging.Bitmap?>(art) : later.Task;
        };
        var window = Window(new AvaToken { Face = new MinionFace(cardId, 3, 2, false) });
        try
        {
            // Art there at once: the redraw is posted from the first draw; drawn directly inside the draw, Avalonia refuses it
            // and the slot stays Surface4.
            if (!atOnce)
            {
                var surface = (Avalonia.Media.ISolidColorBrush)Hearthpulse.UI.Infrastructure.ThemeBrushes.Get("Surface4");
                Assert.Equal(unchecked((int)surface.Color.ToUInt32()), WpfPixel(Frame(window), 44, 62));
                arrived = true;
                later.SetResult(art);
            }

            PumpUntil(() => AvaPortraits.Builds > 0, () => Dispatcher.UIThread.RunJobs());
            Assert.Equal(Red, WpfPixel(Frame(window), 44, 62));
            Assert.Equal(1, AvaPortraits.Builds);
        }
        finally
        {
            window.Close();
            (AvaToken.ArtInMemory, AvaToken.ArtArrival) = (inMemory, arrival);
            AvaPortraits.Clear();
        }
    });

    /// <summary>
    /// AC11, m2: the popup and fifty steps of a replay draw the same card again and again; drawing goes through the cache,
    /// so two tokens of one (card, frame) drawn fifty times each compose its portrait once.
    /// </summary>
    [Fact]
    public void Wpf_tokens_drawn_again_and_again_compose_one_portrait() => WpfThread.RunThemed(() =>
    {
        WpfPortraits.Clear();
        var art = WpfArt();
        var cardId = "REDRAW_" + Guid.NewGuid().ToString("N");
        var inMemory = WpfToken.ArtInMemory;
        WpfToken.ArtInMemory = id => id == cardId ? art : inMemory(id);
        try
        {
            var face = new MinionFace(cardId, 3, 2, false);
            var tokens = new[]
            {
                new WpfToken { Face = face, HorizontalAlignment = HorizontalAlignment.Left },
                new WpfToken { Face = face, Height = 96, HorizontalAlignment = HorizontalAlignment.Left },
            };
            var host = new System.Windows.Controls.StackPanel { Children = { tokens[0], tokens[1] } };
            host.Measure(new Size(200, 300));
            host.Arrange(new Rect(0, 0, 200, 300));
            for (var draw = 0; draw < 50; draw++)
            {
                Array.ForEach(tokens, t => t.InvalidateVisual());
                host.UpdateLayout();
            }

            Assert.Equal(1, WpfPortraits.Builds);
            Assert.Equal(Red, WpfPixel(Snapshot(tokens[0]), 44, 62));
        }
        finally
        {
            WpfToken.ArtInMemory = inMemory;
            WpfPortraits.Clear();
        }
    });

    [Fact]
    public void Avalonia_tokens_drawn_again_and_again_compose_one_portrait() => AvaloniaSkia.Run(() =>
    {
        AvaPortraits.Clear();
        using var art = AvaArt();
        var cardId = "REDRAW_" + Guid.NewGuid().ToString("N");
        var inMemory = AvaToken.ArtInMemory;
        AvaToken.ArtInMemory = id => id == cardId ? art : inMemory(id);
        var face = new MinionFace(cardId, 3, 2, false);
        var tokens = new[] { new AvaToken { Face = face }, new AvaToken { Face = face } };
        var window = Window(tokens);
        try
        {
            for (var draw = 0; draw < 50; draw++)
            {
                Array.ForEach(tokens, t => t.InvalidateVisual());
                _ = Frame(window);
            }

            Assert.Equal(1, AvaPortraits.Builds);
            Assert.Equal(Red, WpfPixel(Frame(window), 44, 62));
        }
        finally
        {
            window.Close();
            AvaToken.ArtInMemory = inMemory;
            AvaPortraits.Clear();
        }
    });

    /// <summary>
    /// Home's first fill: a strip takes its room at once, leaves its first draw to the time after the page's layout, and its
    /// size does not change when it draws.
    /// </summary>
    [Fact]
    public void Wpf_strip_takes_its_room_at_once_and_draws_after_the_page() => WpfThread.RunThemed(() =>
    {
        WpfPortraits.Clear();
        var inMemory = WpfToken.ArtInMemory;
        var art = WpfArt();
        WpfToken.ArtInMemory = id => id == "STRIP" ? art : inMemory(id);
        try
        {
            var strip = new Hearthpulse.App.Overlay.BoardStrip
            {
                ItemHeight = 120,
                Minions = [new Hearthpulse.App.Main.Home.StripMinion(new MinionFace("STRIP", 3, 2, false), string.Empty)],
            };
            var host = new System.Windows.Controls.Border { Child = strip };
            host.Measure(new Size(88, 120));
            host.Arrange(new Rect(0, 0, 88, 120));
            var room = strip.RenderSize;
            Assert.Equal((new Size(88, 120), 0), (room, WpfPortraits.Builds));

            Pump();
            host.UpdateLayout();
            Assert.Equal((room, 1), (strip.RenderSize, WpfPortraits.Builds));
            Assert.Equal(Red, WpfPixel(Snapshot(strip), 44, 62));
        }
        finally
        {
            WpfToken.ArtInMemory = inMemory;
            WpfPortraits.Clear();
        }
    });

    [Fact]
    public void Avalonia_strip_takes_its_room_at_once_and_draws_after_the_page() => AvaloniaSkia.Run(() =>
    {
        AvaPortraits.Clear();
        using var art = AvaArt();
        var inMemory = AvaToken.ArtInMemory;
        AvaToken.ArtInMemory = id => id == "STRIP" ? art : inMemory(id);
        var strip = new Hearthpulse.UI.Overlay.BoardStrip
        {
            ItemHeight = 120,
            Minions = [new Hearthpulse.UI.Main.Home.StripMinion(new MinionFace("STRIP", 3, 2, false), string.Empty)],
        };
        var window = new Avalonia.Controls.Window { Width = 200, Height = 200, Content = new Avalonia.Controls.Canvas { Children = { strip } } };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs(DispatcherPriority.Input);
            var room = strip.Bounds.Size;
            Assert.Equal((new Avalonia.Size(88, 120), 0), (room, AvaPortraits.Builds));

            _ = Frame(window);
            Assert.Equal(Red, WpfPixel(Frame(window), 44, 62));
            Assert.Equal((room, 1), (strip.Bounds.Size, AvaPortraits.Builds));
        }
        finally
        {
            window.Close();
            AvaToken.ArtInMemory = inMemory;
            AvaPortraits.Clear();
        }
    });

    /// <summary>Runs the dispatcher until a worker's result is in; a result that never comes fails the caller's own check.</summary>
    private static void PumpUntil(Func<bool> arrived, Action pump)
    {
        for (var turn = 0; turn < 500 && !arrived(); turn++)
        {
            pump();
            Thread.Sleep(10);
        }

        pump();
    }

    /// <summary>The element as drawn last, without asking it to draw again.</summary>
    private static BitmapSource Snapshot(FrameworkElement token)
    {
        var bitmap = new RenderTargetBitmap(88, 120, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(token);
        return bitmap;
    }

    /// <summary>Runs what the dispatcher holds down to idle: continuations, the posted redraw, layout and render.</summary>
    private static void Pump()
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        _ = System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }

    /// <summary>A window with <paramref name="children"/> stacked from its top left, shown and laid out.</summary>
    private static Avalonia.Controls.Window Window(params Avalonia.Controls.Control[] children)
    {
        var panel = new Avalonia.Controls.Panel
        {
            Width = 88,
            Height = 120,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
        };
        panel.Children.AddRange(children);
        var window = new Avalonia.Controls.Window { Width = 200, Height = 200, Content = panel };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    /// <summary>The window's next frame as the compositor draws it: only invalidated controls draw again.</summary>
    private static BitmapSource Frame(Avalonia.Controls.Window window)
    {
        Dispatcher.UIThread.RunJobs();
        using var frame = Avalonia.Headless.HeadlessWindowExtensions.CaptureRenderedFrame(window)!;
        return Decoded(frame);
    }

    /// <summary>A plain red picture the size CardArt decodes portraits at.</summary>
    private static BitmapSource WpfArt()
    {
        var pixels = Enumerable.Repeat(Red, 200 * 200).ToArray();
        var art = BitmapSource.Create(200, 200, 96, 96, PixelFormats.Bgra32, null, pixels, 200 * 4);
        art.Freeze();
        return art;
    }

    private static Avalonia.Media.Imaging.WriteableBitmap AvaArt()
    {
        var art = new Avalonia.Media.Imaging.WriteableBitmap(new Avalonia.PixelSize(200, 200), new Avalonia.Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using var buffer = art.Lock();
        System.Runtime.InteropServices.Marshal.Copy(Enumerable.Repeat(Red, 200 * 200).ToArray(), 0, buffer.Address, 200 * 200);
        return art;
    }

    /// <summary>An Avalonia bitmap read back through PNG, so both UIs' pixels are checked the same way.</summary>
    private static BitmapSource Decoded(Avalonia.Media.Imaging.Bitmap bitmap)
    {
        using var png = new MemoryStream();
        bitmap.Save(png, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
        png.Position = 0;
        return new PngBitmapDecoder(png, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
    }

    /// <summary>The pixel as 0xAARRGGBB, un-premultiplied.</summary>
    private static int WpfPixel(BitmapSource bitmap, int x, int y)
    {
        var pixel = new int[1];
        new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return pixel[0];
    }

    private static int Argb(System.Windows.Media.Color c) => (c.A << 24) | (c.R << 16) | (c.G << 8) | c.B;
}
