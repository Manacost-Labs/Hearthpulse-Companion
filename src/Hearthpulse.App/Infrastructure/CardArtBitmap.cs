using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SkiaSharp;

namespace Hearthpulse.App.Infrastructure;

/// <summary>Decodes art on the loader's worker thread and returns a bitmap safe to use on the dispatcher.</summary>
internal static class CardArtBitmap
{
    internal static BitmapSource Decode(string file, int width)
    {
        using var stream = File.OpenRead(file);
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.DecodePixelWidth = width;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (Path.GetExtension(file).Equals(".webp", StringComparison.OrdinalIgnoreCase)
            && ex is NotSupportedException or FileFormatException)
        {
            // Some Windows installations have no WIC WebP codec. The same Skia decoder ships with Avalonia.
            stream.Position = 0;
            return DecodeWebP(stream, width);
        }
    }

    internal static BitmapSource DecodeWebP(Stream stream, int width)
    {
        using var codec = SKCodec.Create(stream) ?? throw new FileFormatException("Invalid WebP card image.");
        var source = codec.Info;
        var scale = Math.Min(1f, (float)width / source.Width);
        var size = codec.GetScaledDimensions(scale);
        using var pixels = new SKBitmap(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (codec.GetPixels(pixels.Info, pixels.GetPixels()) != SKCodecResult.Success)
        {
            throw new FileFormatException("WebP card image could not be decoded.");
        }

        var bitmap = BitmapSource.Create(pixels.Width, pixels.Height, 96, 96, PixelFormats.Pbgra32, null,
            pixels.GetPixels(), pixels.ByteCount, pixels.RowBytes);
        bitmap.Freeze();
        return bitmap;
    }
}
