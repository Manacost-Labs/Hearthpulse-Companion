using System.Diagnostics.CodeAnalysis;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// A token's portrait, composed once per card and frame: the art CardArt holds in memory, cut to
/// <see cref="TokenGeometry.ArtSource"/>, scaled with the high-quality filter onto <see cref="TokenGeometry.PortraitBox"/> at
/// <see cref="PixelsPerUnit"/> and masked by the frame's slot (<see cref="TokenEffects.PortraitMask"/>), frozen. The popup
/// and every step of a replay draw the same card again and again: a draw takes it from here and never decodes art or builds a
/// mask. UI thread only; at most <see cref="Capacity"/>, the one used longest ago goes first. Same as the Avalonia one.
/// </summary>
internal static class TokenPortraits
{
    public const int Capacity = 128;

    public const double PixelsPerUnit = 2;

    private static readonly Dictionary<(string CardId, bool Golden), LinkedListNode<((string CardId, bool Golden) Key, Drawing Portrait)>> Index = [];
    private static readonly LinkedList<((string CardId, bool Golden) Key, Drawing Portrait)> Used = new();
    private static readonly byte[]?[] MaskAlpha = new byte[]?[2];
    private static readonly Brush[] Masks = [MaskOver(golden: false), MaskOver(golden: true)];

    /// <summary>Portraits composed so far (tests).</summary>
    internal static int Builds { get; private set; }

    internal static int Count => Index.Count;

    /// <summary>
    /// The slot's mask over <see cref="TokenGeometry.PortraitBox"/>: pushed as an opacity mask while something fills that box
    /// (the portrait being composed, or <c>Surface4</c> while the art is missing).
    /// </summary>
    public static Brush MaskOf(bool golden) => Masks[golden ? 1 : 0];

    public static bool TryGet(string cardId, bool golden, [NotNullWhen(true)] out Drawing? portrait)
    {
        if (Index.TryGetValue((cardId, golden), out var node))
        {
            Used.Remove(node);
            Used.AddFirst(node);
            portrait = node.Value.Portrait;
            return true;
        }

        portrait = null;
        return false;
    }

    /// <summary>The card's portrait, composed from <paramref name="art"/> the first time it is asked for.</summary>
    public static Drawing For(string cardId, bool golden, ImageSource art)
    {
        if (TryGet(cardId, golden, out var portrait))
        {
            return portrait;
        }

        portrait = Compose(art, golden);
        Keep(cardId, golden, portrait);
        return portrait;
    }

    /// <summary>Composes the portrait on a worker thread, for the draw that comes next.</summary>
    public static async Task PrepareAsync(string cardId, bool golden, ImageSource art)
    {
        if (Index.ContainsKey((cardId, golden)))
        {
            return;
        }

        var portrait = await Task.Run(() => Compose(art, golden));
        if (!Index.ContainsKey((cardId, golden)))
        {
            Keep(cardId, golden, portrait);
        }
    }

    private static void Keep(string cardId, bool golden, Drawing portrait)
    {
        Builds++;
        Index[(cardId, golden)] = Used.AddFirst(((cardId, golden), portrait));
        if (Index.Count > Capacity)
        {
            var oldest = Used.Last!;
            Used.RemoveLast();
            Index.Remove(oldest.Value.Key);
        }
    }

    internal static void Clear()
    {
        Index.Clear();
        Used.Clear();
        Builds = 0;
    }

    /// <summary>
    /// Plain pixels, not a RenderTargetBitmap: each of those waits for the render thread, and Home asks for dozens at once.
    /// </summary>
    private static Drawing Compose(ImageSource art, bool golden)
    {
        var bitmap = (BitmapSource)art;
        var box = TokenGeometry.PortraitBox(golden);
        var width = (int)Math.Ceiling(box.Width * PixelsPerUnit);
        var height = (int)Math.Ceiling(box.Height * PixelsPerUnit);
        var source = TokenGeometry.ArtSource(bitmap.PixelWidth, bitmap.PixelHeight, golden);
        var pixels = PixelScaler.Scale(bitmap, new Rect(source.X, source.Y, source.Width, source.Height), width, height);
        var mask = MaskAlpha[golden ? 1 : 0] ??= AlphaOf(golden, box, width, height);
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(((pixels[i] * mask[i >> 2]) + 127) / 255);
        }

        var composed = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        composed.Freeze();
        // Drawn on the token with the default filter: the high-quality one softened the art at the overlay's scale 0.7.
        var portrait = new DrawingGroup();
        RenderOptions.SetBitmapScalingMode(portrait, BitmapScalingMode.Linear);
        portrait.Children.Add(new ImageDrawing(composed, new Rect(box.X, box.Y, box.Width, box.Height)));
        portrait.Freeze();
        return portrait;
    }

    private static byte[] AlphaOf(bool golden, TokenBox box, int width, int height)
    {
        var mask = (BitmapSource)TokenEffects.PortraitMask(golden);
        var perUnit = mask.PixelWidth / TokenGeometry.Width;
        var pixels = PixelScaler.Scale(mask, new Rect(box.X * perUnit, box.Y * perUnit, box.Width * perUnit, box.Height * perUnit), width, height);
        return [.. Enumerable.Range(0, width * height).Select(i => pixels[(i * 4) + 3])];
    }

    private static ImageBrush MaskOver(bool golden)
    {
        var box = TokenGeometry.PortraitBox(golden);
        var mask = new ImageBrush(TokenEffects.PortraitMask(golden))
        {
            Viewbox = new Rect(box.X / TokenGeometry.Width, box.Y / TokenGeometry.Height, box.Width / TokenGeometry.Width, box.Height / TokenGeometry.Height),
            Stretch = Stretch.Fill,
        };
        mask.Freeze();
        return mask;
    }
}
