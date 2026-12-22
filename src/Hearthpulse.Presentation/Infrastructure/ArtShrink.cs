using SkiaSharp;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Infrastructure;
#else
namespace Hearthpulse.UI.Infrastructure;
#endif

/// <summary>
/// Card art as the site keeps it (up to 3000 x 4000 points, several megabytes) made as small as it is drawn before it
/// goes to the disk cache; see <see cref="Hearthpulse.Core.Cards.CardImageFiles.Shrink"/>.
/// </summary>
internal static class ArtShrink
{
    private const int JpegQuality = 88;

    /// <summary>The picture at <paramref name="width"/>, or null when it is not wider or cannot be read.</summary>
    public static byte[]? ToWidth(byte[] image, int width)
    {
        using var data = SKData.CreateCopy(image);
        using var codec = SKCodec.Create(data);
        if (codec is null || codec.Info.Width <= width)
        {
            return null;
        }

        // A JPEG is decoded near the wanted size at once; other formats come whole.
        var near = codec.GetScaledDimensions((float)width / codec.Info.Width);
        if (near.Width < width)
        {
            near = codec.Info.Size;
        }

        using var full = new SKBitmap(new SKImageInfo(near.Width, near.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (codec.GetPixels(full.Info, full.GetPixels()) != SKCodecResult.Success)
        {
            return null;
        }

        var height = Math.Max(1, (int)Math.Round((double)codec.Info.Height * width / codec.Info.Width));
        using var small = full.Resize(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul),
            new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        if (small is null)
        {
            return null;
        }

        // Transparent margins would turn black in a JPEG.
        var opaque = codec.Info.AlphaType == SKAlphaType.Opaque || Opaque(small);
        using var picture = SKImage.FromBitmap(small);
        using var encoded = picture.Encode(opaque ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, JpegQuality);
        return encoded?.ToArray();
    }

    private static bool Opaque(SKBitmap bitmap)
    {
        var pixels = bitmap.GetPixelSpan();
        for (var i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] != 255)
            {
                return false;
            }
        }

        return true;
    }
}
