using System.Net;
using System.Text.Json;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Tests;

/// <summary>
/// The files behind card images both UIs show (Etalon Q5d, D8): where each kind comes from and is kept, the download
/// that keeps web pages out of the cache, the fallback source, addresses without art, and the render cache's trim.
/// </summary>
public sealed class CardImageFilesTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 1, 2];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, 0x4A, 0x46, 0x49, 0x46, 0, 1, 1];
    private static readonly byte[] WebP = [.. "RIFF"u8, 0, 0, 0, 0, .. "WEBPVP8 "u8];
    private static readonly byte[] Page = [.. "<!doctype html><html>"u8];

    [Theory]
    [InlineData(ArtKind.Tile, "tiles/EX1_001.png", "tile/EX1_001.png")]
    [InlineData(ArtKind.Portrait, "256x/EX1_001.jpg", "portrait/EX1_001.jpg")]
    [InlineData(ArtKind.Splash, "512x/EX1_001.jpg", "splash/EX1_001.jpg")]
    [InlineData(ArtKind.Card, "render/latest/ruRU/256x/EX1_001.png", "card/ruRU/EX1_001.png")]
    [InlineData(ArtKind.BattlegroundsCard, "bgs/latest/ruRU/256x/EX1_001.png", "battlegroundscard/ruRU/EX1_001.png")]
    [InlineData(ArtKind.BattlegroundsZoom, "bgs/latest/ruRU/512x/EX1_001.png", "battlegroundszoom/ruRU/EX1_001.png")]
    public void Each_kind_comes_from_its_address_and_lives_in_its_folder(ArtKind kind, string url, string file)
    {
        var (u, f) = CardImageFiles.Art(kind, "EX1_001", "ruRU", Path.Combine("cache", "images"));
        Assert.Equal("https://art.hearthstonejson.com/v1/" + url, u);
        Assert.Equal(Path.Combine("cache", "images", file.Replace('/', Path.DirectorySeparatorChar)), f);
        Assert.Equal($"{kind}:EX1_001", CardImageFiles.Key(kind, "EX1_001"));
    }

    [Fact]
    public void A_render_for_the_pool_browser_keeps_a_folder_per_locale()
    {
        var (url, file) = CardImageFiles.Render("CS2_029", "deDE", "images");
        Assert.Equal("https://art.hearthstonejson.com/v1/render/latest/deDE/256x/CS2_029.png", url);
        Assert.Equal(Path.Combine("images", "render-deDE", "CS2_029.png"), file);
    }

    [Fact]
    public async Task Manacost_catalogue_is_shared_and_keeps_versioned_art_and_golden_renders_separate_from_fallbacks()
    {
        const string tile = "https://api.kolodahearthstone.com/uploads/tile.png?v=123";
        const string portrait = "https://api.hs-manacost.ru/uploads/crop.jpg?v=123";
        const string splash = "https://api.kolodahearthstone.com/uploads/art.jpg?v=123";
        const string normal = "https://api.hs-manacost.ru/v1/renders/BGS_106/normal_256.webp?v=123";
        const string golden = "https://api.hs-manacost.ru/v1/renders/TB_BaconUps_255/golden_512.webp?v=456";
        const string english = "https://art.hearthstonejson.com/v1/bgs/latest/enUS/256x/BGS_106.png";
        var folder = TestDataFolder.Scratch("manacost-art");
        var cacheFile = Path.Combine(folder, "catalogue.json");
        var firstPage = CataloguePage(new
        {
            id = "BGS_106",
            battlegrounds = new { golden = false, golden_card_id = "TB_BaconUps_255" },
            renders = new
            {
                normal = new Dictionary<string, object> { ["256"] = new { url = normal } },
                golden = new Dictionary<string, object> { ["512"] = new { url = golden } },
            },
            images = new
            {
                tile = "https://api.kolodahearthstone.com/uploads/tile-with-text.png",
                horizontal = tile,
                crop = new { url = portrait },
                art = splash,
            },
        }, 1, 201);
        var secondPage = CataloguePage(new { id = "TB_BaconUps_255", battlegrounds = new { golden = true } }, 2, 201);
        var site = new FakeArt
        {
            [CatalogueUrl(1)] = (HttpStatusCode.OK, firstPage),
            [CatalogueUrl(2)] = (HttpStatusCode.OK, secondPage),
            [tile] = (HttpStatusCode.OK, Png),
            [portrait] = (HttpStatusCode.OK, Jpeg),
            [splash] = (HttpStatusCode.OK, Jpeg),
            [normal] = (HttpStatusCode.OK, WebP),
            [golden] = (HttpStatusCode.OK, WebP),
            [english] = (HttpStatusCode.OK, Png),
        };
        using var http = new HttpClient(site);
        var catalogue = new ManacostCardImages(cacheFile);
        var files = new CardImageFiles(downloads: 2);
        var pool = new CardImageFiles(downloads: 1);
        var expected = Path.Combine(folder, "manacost") + Path.DirectorySeparatorChar;
        // Renders kept from earlier sessions: the WebP pool keeps its own count, not the callers' PNG one (10 here).
        var poolFolder = Directory.CreateDirectory(Path.Combine(folder, "manacost", "pool")).FullName;
        for (var i = 0; i < 11; i++)
        {
            await File.WriteAllBytesAsync(Path.Combine(poolFolder, $"old-{i}.webp"), WebP);
        }

        var art = await Task.WhenAll(
            files.FindAsync(http, catalogue, ArtKind.Tile, "BGS_106", "enUS", folder),
            files.FindAsync(http, catalogue, ArtKind.Portrait, "BGS_106", "enUS", folder),
            files.FindAsync(http, catalogue, ArtKind.Splash, "BGS_106", "ruRU", folder),
            files.FindAsync(http, catalogue, ArtKind.BattlegroundsCard, "BGS_106", "ruRU", folder),
            files.FindAsync(http, catalogue, ArtKind.BattlegroundsZoom, "TB_BaconUps_255", "ruRU", folder),
            pool.FindAsync(http, catalogue, ArtKind.Card, "BGS_106", "ruRU", folder, maxPoolFiles: 10));

        Assert.All(art, file => Assert.StartsWith(expected, file!, StringComparison.Ordinal));
        Assert.Equal(Png, await File.ReadAllBytesAsync(art[0]!));
        Assert.Equal(Jpeg, await File.ReadAllBytesAsync(art[1]!));
        Assert.Equal(WebP, await File.ReadAllBytesAsync(art[5]!));
        Assert.Equal(12, Directory.GetFiles(poolFolder).Length);
        Assert.Contains(portrait, site.Asked);
        Assert.Contains(splash, site.Asked);
        Assert.Contains(golden, site.Asked);
        Assert.Single(site.Asked, u => u == CatalogueUrl(1));
        Assert.Single(site.Asked, u => u == CatalogueUrl(2));

        var nextSession = new ManacostCardImages(cacheFile);
        Assert.Equal(art[0], await files.FindAsync(http, nextSession, ArtKind.Tile, "BGS_106", "ruRU", folder));
        Assert.Single(site.Asked, u => u == tile);
        Assert.Single(site.Asked, u => u == CatalogueUrl(1));
        var englishFile = await files.FindAsync(http, nextSession, ArtKind.BattlegroundsCard, "BGS_106", "enUS", folder);
        Assert.Equal(CardImageFiles.Art(ArtKind.BattlegroundsCard, "BGS_106", "enUS", folder).File, englishFile);
        Assert.Contains(english, site.Asked);
    }

    [Fact]
    public async Task Manacost_refresh_uses_a_new_version_and_ignores_html_instead_of_polluting_the_cache()
    {
        const string oldImage = "https://api.hs-manacost.ru/v1/renders/CS2_029/normal_256.webp?v=old";
        const string newImage = "https://api.hs-manacost.ru/v1/renders/CS2_029/normal_256.webp?v=new";
        const string fallback = "https://art.hearthstonejson.com/v1/render/latest/ruRU/256x/CS2_029.png";
        static byte[] PageFor(string url) => CataloguePage(new
        {
            id = "CS2_029",
            renders = new { normal = new Dictionary<string, object> { ["256"] = new { url } } },
        }, 1, 1);
        var folder = TestDataFolder.Scratch("manacost-version");
        var cacheFile = Path.Combine(folder, "catalogue.json");
        var site = new FakeArt
        {
            [CatalogueUrl(1)] = (HttpStatusCode.OK, PageFor(oldImage)),
            [oldImage] = (HttpStatusCode.OK, WebP),
            [newImage] = (HttpStatusCode.OK, Page),
            [fallback] = (HttpStatusCode.OK, Png),
        };
        using var http = new HttpClient(site);
        var files = new CardImageFiles(downloads: 1);
        var original = await files.FindAsync(http, new(cacheFile), ArtKind.Card, "CS2_029", "ruRU", folder);
        Assert.NotNull(original);
        File.SetLastWriteTimeUtc(cacheFile, DateTime.UtcNow.AddDays(-8));
        site[CatalogueUrl(1)] = (HttpStatusCode.OK, PageFor(newImage));
        var after = await files.FindAsync(http, new(cacheFile), ArtKind.Card, "CS2_029", "ruRU", folder);
        Assert.Equal(CardImageFiles.Art(ArtKind.Card, "CS2_029", "ruRU", folder).File, after);
        Assert.Equal(Png, await File.ReadAllBytesAsync(after!));
        Assert.Equal(original, Assert.Single(Directory.GetFiles(Path.GetDirectoryName(original)!)));
        Assert.Contains(newImage, site.Asked);
    }

    private static string CatalogueUrl(int page) => $"https://api.hs-manacost.ru/v1/cards?page={page}&per_page=200";

    private static byte[] CataloguePage(object firstRow, int page, int total)
    {
        var cards = new List<object> { firstRow };
        if (page == 1 && total > 200)
        {
            cards.AddRange(Enumerable.Range(1, 199).Select(static n => new { id = $"FILL_{n}" }));
        }

        var pages = (total + 199) / 200;
        return JsonSerializer.SerializeToUtf8Bytes(new { data = cards, pagination = new { page, total, total_pages = pages } });
    }

    [Fact]
    public void Only_png_jpeg_and_webp_count_as_images()
    {
        Assert.True(CardImageFiles.LooksLikeImage(Png));
        Assert.True(CardImageFiles.LooksLikeImage(Jpeg));
        Assert.True(CardImageFiles.LooksLikeImage(WebP));
        Assert.False(CardImageFiles.LooksLikeImage(Page));
        // Too short to be an image at all.
        Assert.False(CardImageFiles.LooksLikeImage(Png.AsSpan(0, 12)));

        Assert.True(CardImageFiles.LooksLikePng(Png));
        Assert.True(CardImageFiles.LooksLikePng(Png.AsSpan(0, 8)));
        Assert.False(CardImageFiles.LooksLikePng(Png.AsSpan(0, 7)));
        Assert.False(CardImageFiles.LooksLikePng(Jpeg));
    }

    [Fact]
    public void The_pool_browser_keeps_the_whole_frame_with_asymmetric_transparent_margins()
    {
        const int width = 8;
        const int height = 12;
        var pixels = new byte[width * height * 4];
        Assert.Null(CardImageFiles.VisibleBounds(pixels, width, height));
        pixels[(((5 * width) + 2) * 4) + 3] = 255;
        pixels[(((9 * width) + 6) * 4) + 3] = 255;
        Assert.Equal((1, 4, 7, 7), CardImageFiles.VisibleBounds(pixels, width, height));
    }

    [Fact]
    public async Task Missing_images_are_remembered_but_transient_failures_are_retried()
    {
        const string missing = "https://art.hearthstonejson.com/v1/render/latest/enUS/256x/MISSING.png";
        const string busy = "https://art.hearthstonejson.com/v1/render/latest/enUS/256x/BUSY.png";
        var folder = TestDataFolder.Scratch("art-download");
        var catalogue = new ManacostCardImages(Path.Combine(folder, "unused.json"));
        var site = new FakeArt
        {
            [missing] = (HttpStatusCode.NotFound, []),
            [busy] = (HttpStatusCode.ServiceUnavailable, []),
        };
        using var http = new HttpClient(site);
        var files = new CardImageFiles(downloads: 1);

        Assert.Null(await files.FindAsync(http, catalogue, ArtKind.Card, "MISSING", "enUS", folder));
        Assert.Null(await files.FindAsync(http, catalogue, ArtKind.Card, "MISSING", "enUS", folder));
        Assert.Single(site.Asked, u => u == missing);

        Assert.Null(await files.FindAsync(http, catalogue, ArtKind.Card, "BUSY", "enUS", folder));
        site[busy] = (HttpStatusCode.OK, Png);
        var file = await files.FindAsync(http, catalogue, ArtKind.Card, "BUSY", "enUS", folder);
        Assert.NotNull(file);
        Assert.Equal(Png, await File.ReadAllBytesAsync(file));
        Assert.Equal(file, await files.FindAsync(http, catalogue, ArtKind.Card, "BUSY", "enUS", folder));
        Assert.Equal(2, site.Asked.Count(u => u == busy));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(file)!, "*.tmp"));
    }

    [Fact]
    public void The_render_folder_keeps_its_newest_files_once_a_session()
    {
        var folder = TestDataFolder.Scratch("render-trim");
        Directory.CreateDirectory(folder);
        var start = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
        for (var i = 0; i < 5; i++)
        {
            var path = Path.Combine(folder, $"c{i}.png");
            File.WriteAllBytes(path, Png);
            File.SetLastWriteTimeUtc(path, start.AddHours(i));
        }

        File.WriteAllText(Path.Combine(folder, "notes.txt"), "not a render");
        var files = new CardImageFiles(downloads: 1);
        files.TrimOnce(folder, 3);
        Assert.Equal(["c2.png", "c3.png", "c4.png", "notes.txt"], Directory.GetFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));

        // Once a session: files added later stay until the next one.
        File.WriteAllBytes(Path.Combine(folder, "c5.png"), Png);
        files.TrimOnce(folder, 3);
        Assert.Equal(4, Directory.GetFiles(folder, "*.png").Length);

        // A folder not there yet is no error.
        files.TrimOnce(Path.Combine(folder, "none"), 3);
    }

    [Fact]
    public void An_unreadable_file_is_deleted_and_a_missing_one_is_no_error()
    {
        var file = TestDataFolder.Scratch("bad") + ".png";
        File.WriteAllBytes(file, Page);
        CardImageFiles.TryDelete(file);
        Assert.False(File.Exists(file));
        CardImageFiles.TryDelete(file);
    }

    /// <summary>Answers each known address with its status and bytes; any other address fails as a network error.</summary>
    private sealed class FakeArt : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Status, byte[] Body)> _answers = new(StringComparer.Ordinal);

        public List<string> Asked { get; } = [];

        public (HttpStatusCode, byte[]) this[string url]
        {
            set => _answers[url] = value;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            lock (Asked)
            {
                Asked.Add(url);
            }

            if (!_answers.TryGetValue(url, out var answer))
            {
                throw new HttpRequestException("no route to the art server in a test");
            }

            return Task.FromResult(new HttpResponseMessage(answer.Status) { Content = new ByteArrayContent(answer.Body) });
        }
    }
}
