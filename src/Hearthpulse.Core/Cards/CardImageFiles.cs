using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace Hearthpulse.Core.Cards;

/// <summary>The kinds of card image the UIs show.</summary>
public enum ArtKind
{
    /// <summary>Horizontal artwork behind a deck-list row.</summary>
    Tile,

    /// <summary>Card art used for a portrait.</summary>
    Portrait,

    /// <summary>Full Battlegrounds card render.</summary>
    BattlegroundsCard,

    /// <summary>Full-size card art used as a page backdrop.</summary>
    Splash,

    /// <summary>Full Constructed card render (256 px wide) in the card-data locale, shown by the hover preview.</summary>
    Card,

    /// <summary>
    /// Full Battlegrounds card render at 512 px in the card-data locale, only for the hover preview: drawn 280 units wide,
    /// a 256 px render is blurred above 1080p. Lists keep the 256 px <see cref="BattlegroundsCard"/>.
    /// </summary>
    BattlegroundsZoom,
}

/// <summary>
/// Resolves Manacost and HearthstoneJSON images for both UIs. Each loader has its own download limit,
/// while both loaders share the Manacost catalogue.
/// </summary>
public sealed class CardImageFiles
{
    private const int MaxImageBytes = 8 * 1024 * 1024;

    /// <summary>Art up to this size is kept as it came.</summary>
    private const int SmallEnough = 128 * 1024;

    /// <summary>
    /// Manacost renders kept for the pool and card browsers. Its 256 px WebP renders average about 25 KB (30 sampled,
    /// 2026-12-21), a quarter of a HearthstoneJSON PNG: a session may collect every collectible card (about 6,900, some
    /// 200 MB); the next start keeps the most recently used within <see cref="CacheCleanup.BrowseBytes"/>.
    /// </summary>
    internal const int MaxManacostPoolFiles = 8000;

    /// <summary>HearthstoneJSON's image server.</summary>
    public const string Server = "https://art.hearthstonejson.com/v1/";

    private static readonly Lazy<ManacostCardImages> Manacost = new(() =>
        new ManacostCardImages(Path.Combine(AppPaths.Cache, "api", "manacost-card-images.json")));

    private readonly SemaphoreSlim _downloads;

    /// <summary>404s and non-images stay missing for this app session.</summary>
    private readonly ConcurrentDictionary<string, bool> _missing = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, bool> _trimmed = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Makes a picture as narrow as given (null: keep it): the site's full art is up to 3000 x 4000 points and several
    /// megabytes, a portrait is drawn at 200. Decoding needs the hosts' graphics library, so they set it.
    /// </summary>
    public Func<byte[], int, byte[]?>? Shrink { get; init; }

    /// <param name="downloads">How many downloads may run at the same time.</param>
    public CardImageFiles(int downloads) => _downloads = new SemaphoreSlim(downloads);

    /// <summary>The memory cache key of an image.</summary>
    public static string Key(ArtKind kind, string cardId) => $"{kind}:{cardId}";

    /// <summary>
    /// The HearthstoneJSON fallback address and cache file. Renders carry the card text, so each locale keeps its own copies.
    /// </summary>
    public static (string Url, string File) Art(ArtKind kind, string cardId, string locale, string imagesFolder)
    {
        var (url, ext) = kind switch
        {
            ArtKind.Tile => ($"{Server}tiles/{cardId}.png", "png"),
            ArtKind.Portrait => ($"{Server}256x/{cardId}.jpg", "jpg"),
            ArtKind.Splash => ($"{Server}512x/{cardId}.jpg", "jpg"),
            ArtKind.Card => ($"{Server}render/latest/{locale}/256x/{cardId}.png", "png"),
            ArtKind.BattlegroundsZoom => ($"{Server}bgs/latest/{locale}/512x/{cardId}.png", "png"),
            _ => ($"{Server}bgs/latest/{locale}/256x/{cardId}.png", "png"),
        };
        var dir = kind is ArtKind.Card or ArtKind.BattlegroundsCard or ArtKind.BattlegroundsZoom
            ? Path.Combine(imagesFolder, kind.ToString().ToLowerInvariant(), locale)
            : Path.Combine(imagesFolder, kind.ToString().ToLowerInvariant());
        return (url, Path.Combine(dir, $"{cardId}.{ext}"));
    }

    /// <summary>The HearthstoneJSON fallback and cache file for the card pool browser.</summary>
    public static (string Url, string File) Render(string cardId, string locale, string imagesFolder) =>
        ($"{Server}render/latest/{locale}/256x/{cardId}.png", Path.Combine(imagesFolder, "render-" + locale, cardId + ".png"));

    /// <summary>Resolves and caches an image for any card surface in either UI.</summary>
    public Task<string?> FindAsync(HttpClient? http, ArtKind kind, string cardId, string locale, string imagesFolder,
        int? maxPoolFiles = null, Func<string, bool>? fileExists = null) =>
        FindAsync(http, Manacost.Value, kind, cardId, locale, imagesFolder, maxPoolFiles, fileExists ?? File.Exists);

    internal async Task<string?> FindAsync(HttpClient? http, ManacostCardImages catalogue, ArtKind kind, string cardId,
        string locale, string imagesFolder, int? maxPoolFiles = null, Func<string, bool>? fileExists = null)
    {
        fileExists ??= File.Exists;
        if (kind is ArtKind.Tile or ArtKind.Portrait or ArtKind.Splash || locale == "ruRU")
        {
            var cards = await catalogue.GetAsync(http).ConfigureAwait(false);
            if (cards is not null && cards.TryGetValue(cardId, out var media))
            {
                var folder = Path.Combine(imagesFolder, "manacost", maxPoolFiles.HasValue ? "pool" : kind.ToString().ToLowerInvariant());
                foreach (var url in ManacostUrls(media, kind))
                {
                    if (!IsManacostUrl(url, out var uri))
                    {
                        continue;
                    }

                    var version = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(url)), 0, 12);
                    var path = Path.Combine(folder, version + Path.GetExtension(uri.AbsolutePath));
                    TrimOnce(folder, maxPoolFiles.HasValue ? MaxManacostPoolFiles : 4000, "*");
                    if (await FindFileAsync(http, url, path, fileExists, StoredWidth(kind)).ConfigureAwait(false))
                    {
                        return path;
                    }
                }
            }
        }

        var (fallbackUrl, file) = maxPoolFiles.HasValue ? Render(cardId, locale, imagesFolder) : Art(kind, cardId, locale, imagesFolder);
        if (maxPoolFiles is int max)
        {
            TrimOnce(Path.GetDirectoryName(file)!, max);
        }

        return await FindFileAsync(http, fallbackUrl, file, fileExists).ConfigureAwait(false) ? file : null;
    }

    /// <summary>How wide the site's art is kept, as HearthstoneJSON serves the same kinds; 0: renders and tiles come at their size.</summary>
    private static int StoredWidth(ArtKind kind) => kind switch
    {
        ArtKind.Portrait => 256,
        ArtKind.Splash => 512,
        _ => 0,
    };

    private static string?[] ManacostUrls(ManacostCardImages.Media media, ArtKind kind) => kind switch
    {
        ArtKind.Tile => [media.Horizontal],
        ArtKind.Portrait => [media.Crop, media.Art],
        ArtKind.Splash => [media.Art, media.Crop],
        ArtKind.BattlegroundsZoom => [media.Render512],
        _ => [media.Render256],
    };

    private static bool IsManacostUrl([NotNullWhen(true)] string? url, [NotNullWhen(true)] out Uri? uri) =>
        Uri.TryCreate(url, UriKind.Absolute, out uri) && url is not null && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
        && uri.UserInfo.Length == 0 && uri.Host is "api.hs-manacost.ru" or "api.kolodahearthstone.com";

    private async Task<bool> FindFileAsync(HttpClient? http, string url, string file, Func<string, bool> fileExists, int storedWidth = 0)
    {
        if (fileExists(file))
        {
            return true;
        }

        if (http is null || Isolation.On)
        {
            return false;
        }

        await _downloads.WaitAsync().ConfigureAwait(false);
        try
        {
            return fileExists(file) || await TryDownloadArtAsync(http, url, file, storedWidth).ConfigureAwait(false);
        }
        finally
        {
            _downloads.Release();
        }
    }

    /// <summary>
    /// PNG, JPEG or WebP signature. A proxy or a captive portal can answer 200 with a web page, which must never land
    /// in the image cache: it would fail to decode for that card on every later start.
    /// </summary>
    public static bool LooksLikeImage(ReadOnlySpan<byte> bytes) =>
        bytes.Length > 12
        && (LooksLikePng(bytes)
            || (bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            || (bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F' && bytes[3] == (byte)'F'
                && bytes[8] == (byte)'W' && bytes[9] == (byte)'E' && bytes[10] == (byte)'B' && bytes[11] == (byte)'P'));

    /// <summary>PNG signature (its first four bytes).</summary>
    public static bool LooksLikePng(ReadOnlySpan<byte> bytes) =>
        bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;

    /// <summary>Finds the visible part of a BGRA or RGBA render with variable transparent margins.</summary>
    public static (int X, int Y, int Width, int Height)? VisibleBounds(ReadOnlySpan<byte> pixels, int width, int height)
    {
        var left = width;
        var right = -1;
        var top = height;
        var bottom = -1;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                if (pixels[(((y * width) + x) * 4) + 3] < 16)
                {
                    continue;
                }

                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = y;
            }
        }

        if (right < left || bottom < top)
        {
            return null;
        }

        // Keep one pixel of antialiased edge outside the solid part of the frame.
        left = Math.Max(0, left - 1);
        top = Math.Max(0, top - 1);
        right = Math.Min(width, right + 2);
        bottom = Math.Min(height, bottom + 2);
        return left == 0 && top == 0 && right == width && bottom == height ? null : (left, top, right - left, bottom - top);
    }

    private async Task<bool> TryDownloadArtAsync(HttpClient http, string url, string file, int storedWidth)
    {
        if (_missing.ContainsKey(url))
        {
            return false;
        }

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    _missing[url] = true;
                }

                return false;
            }

            await response.Content.LoadIntoBufferAsync(MaxImageBytes, timeout.Token).ConfigureAwait(false);
            var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
            if (!LooksLikeImage(bytes))
            {
                _missing[url] = true;
                Diag.Info($"Art download was not an image ({url})");
                return false;
            }

            if (storedWidth > 0 && bytes.Length > SmallEnough && Shrink?.Invoke(bytes, storedWidth) is { Length: > 0 } small && small.Length < bytes.Length)
            {
                bytes = small;
            }

            await SaveAsync(file, bytes).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException
            or UnauthorizedAccessException or ObjectDisposedException)
        {
            Diag.Error($"Art download failed ({url})", ex);
            return false;
        }
    }

    /// <summary>Writes beside the file and moves it in, so a half-written image never sits under the card's name.</summary>
    private static async Task SaveAsync(string file, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = $"{file}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, bytes).ConfigureAwait(false);
            File.Move(temp, file, overwrite: true);
        }
        finally
        {
            TryDelete(temp);
        }
    }

    /// <summary>
    /// Once per session and folder: keeps the newest <paramref name="maxFiles"/> PNGs in <paramref name="dir"/> (a Wild
    /// pool alone can be thousands of renders, ~100 KB each).
    /// </summary>
    public void TrimOnce(string dir, int maxFiles) => TrimOnce(dir, maxFiles, "*.png");

    private void TrimOnce(string dir, int maxFiles, string pattern)
    {
        if (!Directory.Exists(dir) || !_trimmed.TryAdd(dir, true))
        {
            return;
        }

        try
        {
            var files = new DirectoryInfo(dir).EnumerateFiles(pattern).Where(static file => file.Extension != ".tmp");
            foreach (var old in files.OrderByDescending(f => f.LastWriteTimeUtc).Skip(maxFiles))
            {
                old.Delete();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("Card render cache not trimmed", ex);
        }
    }

    /// <summary>Deletes a cached image that cannot be decoded, so a later session downloads it again; a locked file stays.</summary>
    public static void TryDelete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
