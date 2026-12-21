using System.IO;
using System.Windows.Media;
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
}
