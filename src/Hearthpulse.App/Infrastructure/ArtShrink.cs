using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Hearthpulse.App.Infrastructure;

/// <summary>
/// Card art as the site keeps it (up to 3000 x 4000 points, several megabytes) made as small as it is drawn before it
/// goes to the disk cache; see <see cref="Hearthpulse.Core.Cards.CardImageFiles.Shrink"/>. With Windows' own codecs: this
/// app carries no Skia (docs/package-size.md).
/// </summary>
internal static class ArtShrink
{
    private const int JpegQuality = 88;

    /// <summary>The picture at <paramref name="width"/>, or null when it is not wider or cannot be read.</summary>
    public static byte[]? ToWidth(byte[] image, int width)
    {
        try
        {
            if (Small(image, width) is not { } small)
            {
                return null;
            }

            // Transparent margins would turn black in a JPEG.
            BitmapEncoder encoder = Opaque(small) ? new JpegBitmapEncoder { QualityLevel = JpegQuality } : new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(small));
            using var encoded = new MemoryStream();
            encoder.Save(encoded);
            return encoded.ToArray();
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or FormatException or ArgumentException
            or InvalidOperationException or OverflowException or COMException)
        {
            // Not a picture: kept as it came, and its reader says so.
            return null;
        }
    }

    private static BitmapSource? Small(byte[] image, int width)
    {
        using var stream = new MemoryStream(image, writable: false);
        int fullWidth, fullHeight;
        try
        {
            var full = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
            (fullWidth, fullHeight) = (full.PixelWidth, full.PixelHeight);
        }
        catch (NotSupportedException) when (image.AsSpan().StartsWith("RIFF"u8))
        {
            // A Windows without the WebP codec.
            stream.Position = 0;
            return CardArtBitmap.DecodeWebP(stream, width);
        }

        if (fullWidth <= width)
        {
            return null;
        }

        stream.Position = 0;
        var small = new BitmapImage();
        small.BeginInit();
        small.CacheOption = BitmapCacheOption.OnLoad;
        small.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        small.DecodePixelWidth = width;
        small.DecodePixelHeight = Math.Max(1, (int)Math.Round((double)fullHeight * width / fullWidth));
        small.StreamSource = stream;
        small.EndInit();
        return small;
    }

    private static bool Opaque(BitmapSource bitmap)
    {
        var pixels = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        var row = new byte[pixels.PixelWidth * 4];
        for (var y = 0; y < pixels.PixelHeight; y++)
        {
            pixels.CopyPixels(new Int32Rect(0, y, pixels.PixelWidth, 1), row, row.Length, 0);
            for (var i = 3; i < row.Length; i += 4)
            {
                if (row[i] != 255)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
