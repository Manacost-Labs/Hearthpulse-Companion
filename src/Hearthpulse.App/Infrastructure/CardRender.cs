using System.Buffers;
using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.App.Infrastructure;

/// <summary>
/// Card-pool browser renders for <c>i:CardRender.Card="{Binding CardId}"</c>. The browser has its own cache
/// and decode limit so loading a pool does not evict hover previews.
/// </summary>
public static class CardRender
{
    // A cropped render is about 0.25 MB decoded (about 120 fit); the pool browser shows a few dozen at a time.
    private const long MaxCachedBytes = 32L * 1024 * 1024;

    private static readonly SizedCache<ImageSource> Memory = new(MaxCachedBytes, CardArt.PixelBytes);
    private static readonly ConcurrentDictionary<string, Task<ImageSource?>> Pending = new();
    private static readonly ConcurrentDictionary<string, bool> Failed = new();

    // About 200 MB of HearthstoneJSON's 256 px PNG renders on disk; Manacost's smaller WebP renders keep their own count
    // (CardImageFiles.MaxManacostPoolFiles).
    private const int MaxDiskFiles = 2000;
    private static readonly CardImageFiles Files = new(downloads: 4);
    private static readonly SemaphoreSlim Decodes = new(3);

    public static readonly DependencyProperty CardProperty = DependencyProperty.RegisterAttached(
        "Card", typeof(string), typeof(CardRender), new PropertyMetadata(null, (d, e) => Apply(d, e.NewValue as string)));

    public static string? GetCard(DependencyObject d) => (string?)d.GetValue(CardProperty);

    public static void SetCard(DependencyObject d, string? value) => d.SetValue(CardProperty, value);

    /// <summary>Loads still running (the off-screen renderer waits for them).</summary>
    public static int InFlight => Pending.Count(p => !p.Value.IsCompleted);

    /// <summary>Forgets the decoded renders, as <see cref="CardArt.DropDecoded"/>.</summary>
    internal static void DropDecoded() => Memory.Clear();

    // Property callbacks cannot await; a failed load is logged instead of reaching the app's crash handler.
    private static void Apply(DependencyObject target, string? cardId) => ApplyAsync(target, cardId).Forget("Card image");

    private static async Task ApplyAsync(DependencyObject target, string? cardId)
    {
        if (target is not Image image)
        {
            return;
        }

        if (string.IsNullOrEmpty(cardId))
        {
            image.Source = null;
            return;
        }

        var key = Key(cardId);
        if (Memory.TryGetValue(key, out var cached))
        {
            image.Source = cached;
            return;
        }

        image.Source = null;
        var loaded = await Pending.GetOrAdd(key, static (_, id) => LoadAsync(id), cardId);
        // A virtualized row may show another card by now.
        if (Equals(image.GetValue(CardProperty), cardId))
        {
            image.Source = loaded;
        }
    }

    private static string Key(string cardId) => $"{CardArt.Locale}:{cardId}";

    private static async Task<ImageSource?> LoadAsync(string cardId)
    {
        // Never finish synchronously: the task must be in Pending before it removes itself (end of this method).
        await Task.Yield();
        var key = Key(cardId);
        ImageSource? image = null;
        try
        {
            if (!Failed.ContainsKey(key))
            {
                var file = await Files.FindAsync(CardArt.Http, ArtKind.Card, cardId, CardArt.Locale, AppPaths.Images,
                    maxPoolFiles: MaxDiskFiles).ConfigureAwait(false);
                if (file is not null)
                {
                    await Decodes.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        image = await Task.Run(() => Decode(file)).ConfigureAwait(false);
                    }
                    // A file the start-up clean-up just removed is not unreadable: it is fetched again next time.
                    catch (Exception ex) when (ex is not (OutOfMemoryException or FileNotFoundException or DirectoryNotFoundException))
                    {
                        Failed[key] = true;
                        Diag.Error($"Cached card render {cardId} is unreadable and was deleted", ex);
                        CardImageFiles.TryDelete(file);
                    }
                    finally
                    {
                        Decodes.Release();
                    }
                }
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException)
        {
            Diag.Error($"Card render {cardId} unavailable", ex);
        }

        if (image is not null)
        {
            Memory.Set(key, image);
        }

        Pending.TryRemove(key, out _);
        return image;
    }

    /// <summary>The card itself inside the 256x388 render; the rest is transparent margin.</summary>
    private static readonly Int32Rect Visible = new(15, 38, 215, 303);

    private static BitmapSource Decode(string file)
    {
        var bitmap = CardArtBitmap.Decode(file, 256);
        var visible = Path.GetExtension(file).Equals(".webp", StringComparison.OrdinalIgnoreCase)
            ? AlphaBounds(bitmap)
            : bitmap.PixelWidth == 256 && bitmap.PixelHeight == 388 ? Visible : Int32Rect.Empty;
        if (visible.IsEmpty)
        {
            return bitmap;
        }

        // A copy of the visible part: a CroppedBitmap would keep the whole 256x388 render alive in the cache (and a
        // WriteableBitmap holds two buffers).
        var crop = new CroppedBitmap(bitmap, visible);
        var stride = visible.Width * ((crop.Format.BitsPerPixel + 7) / 8);
        var pixels = new byte[stride * visible.Height];
        crop.CopyPixels(pixels, stride, 0);
        var card = BitmapSource.Create(visible.Width, visible.Height, bitmap.DpiX, bitmap.DpiY, crop.Format, crop.Palette, pixels, stride);
        card.Freeze();
        return card;
    }

    private static Int32Rect AlphaBounds(BitmapSource bitmap)
    {
        var stride = bitmap.PixelWidth * 4;
        var bytes = ArrayPool<byte>.Shared.Rent(stride * bitmap.PixelHeight);
        try
        {
            var alpha = new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0);
            alpha.CopyPixels(bytes, stride, 0);
            return CardImageFiles.VisibleBounds(bytes, bitmap.PixelWidth, bitmap.PixelHeight) is { } bounds
                ? new Int32Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height) : Int32Rect.Empty;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }
}
