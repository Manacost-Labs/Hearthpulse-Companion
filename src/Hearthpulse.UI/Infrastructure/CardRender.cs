using System.Buffers;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.UI.Infrastructure;

/// <summary>
/// Card-pool browser renders for <c>i:CardRender.Card="{Binding CardId}"</c>. The browser has its own cache
/// and decode limit so loading a pool does not evict hover previews.
/// </summary>
public static class CardRender
{
    // A 256 px render is about 0.4 MB decoded (the crop keeps it whole; about 120 fit); the pool browser shows a few
    // dozen at a time.
    private const long MaxCachedBytes = 48L * 1024 * 1024;

    private static readonly SizedCache<IImage> Memory = new(MaxCachedBytes, PixelBytes);
    private static readonly ConcurrentDictionary<string, Task<(Bitmap? Image, PixelRect? Bounds)>> Pending = new();
    private static readonly ConcurrentDictionary<string, bool> Failed = new();

    // About 200 MB of HearthstoneJSON's 256 px PNG renders on disk; Manacost's smaller WebP renders keep their own count
    // (CardImageFiles.MaxManacostPoolFiles).
    private const int MaxDiskFiles = 2000;
    private static readonly CardImageFiles Files = new(downloads: 4);
    private static readonly SemaphoreSlim Decodes = new(3);

    public static readonly AttachedProperty<string?> CardProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Card", typeof(CardRender));

    static CardRender()
    {
        CardProperty.Changed.AddClassHandler<Control>((c, e) => Apply(c, e.NewValue as string));
    }

    public static string? GetCard(Control c) => c.GetValue(CardProperty);

    public static void SetCard(Control c, string? value) => c.SetValue(CardProperty, value);

    /// <summary>Loads still running (the off-screen renderer waits for them).</summary>
    public static int InFlight => Pending.Count(p => !p.Value.IsCompleted);

    // Property callbacks cannot await; a failed load is logged instead of reaching the app's crash handler.
    private static void Apply(Control target, string? cardId) => ApplyAsync(target, cardId).Forget("Card image");

    private static async Task ApplyAsync(Control target, string? cardId)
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
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            // Cropping makes an Avalonia object: on the UI thread only.
            var card = Memory.TryGetValue(key, out var known) ? known
                : loaded.Image is { } bitmap ? Remember(key, loaded.Bounds is { } crop ? new CroppedBitmap(bitmap, crop) : bitmap) : null;
            // A virtualized row may show another card by now.
            if (Equals(image.GetValue(CardProperty), cardId))
            {
                image.Source = card;
            }
        });
    }

    private static IImage Remember(string key, IImage image)
    {
        Memory.Set(key, image);
        return image;
    }

    /// <summary>Decoded size of an image; a cropped bitmap keeps its whole source alive.</summary>
    private static long PixelBytes(IImage image) => image switch
    {
        CroppedBitmap { Source: Bitmap source } => CardArt.PixelBytes(source),
        Bitmap bitmap => CardArt.PixelBytes(bitmap),
        _ => 0,
    };

    private static string Key(string cardId) => $"{CardArt.Locale}:{cardId}";

    private static async Task<(Bitmap? Image, PixelRect? Bounds)> LoadAsync(string cardId)
    {
        // Never finish synchronously: the task must be in Pending before it removes itself (end of this method).
        await Task.Yield();
        var key = Key(cardId);
        Bitmap? image = null;
        PixelRect? bounds = null;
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
                        (image, bounds) = await Task.Run(() => Decode(file)).ConfigureAwait(false);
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
        catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException or UnauthorizedAccessException
                                       or InvalidOperationException or ArgumentException)
        {
            Diag.Error($"Card render {cardId} unavailable", ex);
        }

        Pending.TryRemove(key, out _);
        return (image, bounds);
    }

    private static (Bitmap Image, PixelRect? Bounds) Decode(string file)
    {
        using var stream = File.OpenRead(file);
        var bitmap = Bitmap.DecodeToWidth(stream, 256, BitmapInterpolationMode.HighQuality);
        if (!Path.GetExtension(file).Equals(".webp", StringComparison.OrdinalIgnoreCase))
        {
            return (bitmap, bitmap.PixelSize == new PixelSize(256, 388) ? new PixelRect(15, 38, 215, 303) : null);
        }

        if (bitmap.Format is not { BitsPerPixel: 32 } || bitmap.AlphaFormat is null or AlphaFormat.Opaque)
        {
            return (bitmap, null);
        }

        var size = bitmap.PixelSize;
        var stride = size.Width * 4;
        var bytes = ArrayPool<byte>.Shared.Rent(stride * size.Height);
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(size), pin.AddrOfPinnedObject(), bytes.Length, stride);
            return (bitmap, CardImageFiles.VisibleBounds(bytes, size.Width, size.Height) is { } bounds
                ? new PixelRect(bounds.X, bounds.Y, bounds.Width, bounds.Height) : null);
        }
        finally
        {
            pin.Free();
            ArrayPool<byte>.Shared.Return(bytes);
        }
    }
}
