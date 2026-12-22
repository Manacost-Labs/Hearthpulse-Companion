using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sdcb.SimdCodecs.Webp;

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
            // Some Windows installations have no WIC WebP codec (N, LTSC, the Store extension removed).
            stream.Position = 0;
            return DecodeWebP(stream, width);
        }
    }

    /// <summary>The managed decoder: 0.5 MB beside the app, where Skia's native library was 11.6 MB for this one job.</summary>
    internal static BitmapSource DecodeWebP(Stream stream, int width)
    {
        var data = new byte[stream.Length - stream.Position];
        stream.ReadExactly(data);
        int fullWidth, fullHeight;
        byte[] pixels;
        try
        {
            var info = WebpDecoder.ReadInfo(data);
            (fullWidth, fullHeight) = (info.Width, info.Height);
            pixels = new byte[fullWidth * fullHeight * 4];
            WebpDecoder.DecodeTo(data, pixels);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new FileFormatException("WebP card image could not be decoded.", ex);
        }

        // RGBA to WPF's BGRA.
        for (var i = 0; i < pixels.Length; i += 4)
        {
            (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        }

        BitmapSource bitmap = new FormatConvertedBitmap(
            BitmapSource.Create(fullWidth, fullHeight, 96, 96, PixelFormats.Bgra32, null, pixels, fullWidth * 4), PixelFormats.Pbgra32, null, 0);
        if (width < fullWidth)
        {
            var scale = (double)width / fullWidth;
            bitmap = new TransformedBitmap(bitmap, new ScaleTransform(scale, scale));
        }

        // Drawn now, on this thread; the full-size pixels are let go.
        bitmap = new CachedBitmap(bitmap, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        bitmap.Freeze();
        return bitmap;
    }
}
