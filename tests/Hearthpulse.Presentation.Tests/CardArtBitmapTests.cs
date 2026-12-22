using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.Presentation.Tests;

public sealed class CardArtBitmapTests
{
    [Fact]
    public void The_webp_fallback_produces_a_frozen_bitmap_with_alpha_without_wic()
    {
        // A 4 x 8 lossless WebP filled with semi-transparent pixels.
        using var sample = new MemoryStream(Convert.FromBase64String("UklGRh4AAABXRUJQVlA4TBEAAAAvA8ABEAdQgf6XrICBiOh/AAA="));
        var image = CardArtBitmap.DecodeWebP(sample, 4);

        Assert.True(image.IsFrozen);
        Assert.Equal(4, image.PixelWidth);
        Assert.Equal(8, image.PixelHeight);
        Assert.Equal(PixelFormats.Pbgra32, image.Format);
        var pixels = new byte[4 * 8 * 4];
        image.CopyPixels(pixels, 4 * 4, 0);
        Assert.Equal(128, pixels[3]);
    }

    /// <summary>The app keeps the site's full art no larger than it is drawn, as the other one does (ArtShrinkTests).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Full_art_becomes_small_with_its_shape_and_its_transparent_margins(bool margins)
    {
        var small = ArtShrink.ToWidth(Picture(750, 1000, margins), 256)!;

        var frame = BitmapDecoder.Create(new MemoryStream(small), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal(margins, frame.Decoder is PngBitmapDecoder);
        Assert.Equal((256, 341), (frame.PixelWidth, frame.PixelHeight));
        var pixels = new byte[256 * 341 * 4];
        new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, 256 * 4, 0);
        Assert.Equal(margins ? 0 : 255, pixels[(10 * 256 + 10) * 4 + 3]);
        // The picture is the same: red on the left, blue on the right.
        var (left, right) = ((170 * 256 + 60) * 4, (170 * 256 + 200) * 4);
        Assert.True(pixels[left + 2] > 150 && pixels[left] < 110);
        Assert.True(pixels[right] > 150 && pixels[right + 2] < 110);
    }

    [Fact]
    public void Small_art_or_no_picture_is_left_alone()
    {
        Assert.Null(ArtShrink.ToWidth(Picture(256, 256, margins: false), 256));
        Assert.Null(ArtShrink.ToWidth([1, 2, 3, 4], 256));
        Assert.Null(ArtShrink.ToWidth([], 256));
    }

    /// <summary>A PNG from red to blue, left to right.</summary>
    private static byte[] Picture(int width, int height, bool margins)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (margins && (x < 100 || y < 100 || x >= width - 100 || y >= height - 100))
                {
                    continue;
                }

                var i = (y * width + x) * 4;
                (pixels[i], pixels[i + 2], pixels[i + 3]) = ((byte)(255 * x / width), (byte)(255 - (255 * x / width)), 255);
            }
        }

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
