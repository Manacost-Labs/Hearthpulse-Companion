using System.Net;
using System.Text.Json;
using Hearthpulse.Core.Cards;
using Hearthpulse.UI.Infrastructure;
using SkiaSharp;

namespace Hearthpulse.Tests;

/// <summary>The site's full art goes to the disk cache no larger than it is drawn.</summary>
public sealed class ArtShrinkTests : IDisposable
{
    private readonly string _folder = TestDataFolder.Scratch("hp-shrink");

    public void Dispose() => TestDataFolder.TryDelete(_folder);

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Png)]
    public void Full_art_becomes_a_small_jpeg_of_the_same_shape(SKEncodedImageFormat format)
    {
        var art = Picture(750, 1000, format, margin: 0);
        var small = ArtShrink.ToWidth(art, 256)!;
        using var codec = SKCodec.Create(new MemoryStream(small));
        Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
        Assert.Equal((256, 341), (codec.Info.Width, codec.Info.Height));
        Assert.True(small.Length < 128 * 1024, $"{small.Length} bytes");
        using var pixels = SKBitmap.Decode(small);
        // The picture is the same: red on the left, blue on the right.
        Assert.True(pixels.GetPixel(40, 170).Red > 150 && pixels.GetPixel(40, 170).Blue < 110);
        Assert.True(pixels.GetPixel(215, 170).Blue > 150 && pixels.GetPixel(215, 170).Red < 110);
    }

    [Fact]
    public void Transparent_margins_stay_transparent()
    {
        var small = ArtShrink.ToWidth(Picture(600, 600, SKEncodedImageFormat.Png, margin: 120), 300)!;
        using var pixels = SKBitmap.Decode(small);
        Assert.Equal(0, pixels.GetPixel(10, 10).Alpha);
        Assert.Equal(255, pixels.GetPixel(150, 150).Alpha);
    }

    [Fact]
    public void Art_that_is_small_already_or_no_picture_is_left_alone()
    {
        Assert.Null(ArtShrink.ToWidth(Picture(256, 256, SKEncodedImageFormat.Jpeg, margin: 0), 256));
        Assert.Null(ArtShrink.ToWidth([1, 2, 3, 4], 256));
        Assert.Null(ArtShrink.ToWidth([], 256));
    }

    [Theory]
    [InlineData(ArtKind.Portrait, 256)]
    [InlineData(ArtKind.Splash, 512)]
    public async Task The_cache_keeps_the_site_s_art_at_the_width_it_is_drawn(ArtKind kind, int width)
    {
        const string url = "https://api.kolodahearthstone.com/uploads/art.png?v=1";
        var art = Picture(750, 1000, SKEncodedImageFormat.Png, margin: 0);
        var catalogue = JsonSerializer.SerializeToUtf8Bytes(new { data = new[] { new { id = "CS2_029", images = new { art = url } } }, pagination = new { page = 1, total = 1, total_pages = 1 } });
        using var http = new HttpClient(new Site(uri => uri == url ? art : uri.Contains("/v1/cards?", StringComparison.Ordinal) ? catalogue : null));
        var files = new CardImageFiles(downloads: 1) { Shrink = ArtShrink.ToWidth };
        var file = await files.FindAsync(http, new ManacostCardImages(Path.Combine(_folder, "catalogue.json")), kind, "CS2_029", "ruRU", _folder);
        Assert.NotNull(file);
        using var codec = SKCodec.Create(new MemoryStream(await File.ReadAllBytesAsync(file)));
        Assert.Equal(width, codec.Info.Width);
        Assert.True(new FileInfo(file).Length < art.Length / 4);
    }

    /// <summary>Red to blue from left to right with some noise, inside a transparent margin.</summary>
    private static byte[] Picture(int width, int height, SKEncodedImageFormat format, int margin)
    {
        using var bitmap = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        var random = new Random(1);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var inside = x >= margin && y >= margin && x < width - margin && y < height - margin;
                bitmap.SetPixel(x, y, inside ? new SKColor((byte)(255 - (255 * x / width)), (byte)random.Next(40), (byte)(255 * x / width)) : SKColors.Transparent);
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 92);
        return data.ToArray();
    }

    private sealed class Site(Func<string, byte[]?> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request.RequestUri!.AbsoluteUri) is { } body
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
