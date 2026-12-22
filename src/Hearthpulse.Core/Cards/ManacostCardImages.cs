using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hearthpulse.Core.Cards;

/// <summary>One paginated image catalogue shared by the art and card-pool loaders.</summary>
internal sealed class ManacostCardImages(string cacheFile)
{
    private const string Origin = "https://api.hs-manacost.ru";
    private const int PageSize = 200;
    private const int MaxPages = 250;
    private const int MaxPageBytes = 8 * 1024 * 1024;
    // The index is 73 pages (about 11 MB compressed); images change rarely and carry their own ?v= key. A card the
    // index does not have yet (a new set) shows its HearthstoneJSON image until the next refresh.
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions CacheJson = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly Lock _gate = new();
    private ManacostImageTable? _cards;
    private Task<ManacostImageTable?>? _loading;
    private DateTime _nextRefresh;
    private bool _readDisk;

    internal Task<ManacostImageTable?> GetAsync(HttpClient? http)
    {
        lock (_gate)
        {
            if (_loading is { IsCompleted: false } loading)
            {
                return _cards is null ? loading : Task.FromResult<ManacostImageTable?>(_cards);
            }

            if (DateTime.UtcNow < _nextRefresh || _readDisk && (http is null || Isolation.On))
            {
                return Task.FromResult(_cards);
            }

            _loading = Task.Run(() => RefreshAsync(http));
            return _cards is null ? _loading : Task.FromResult<ManacostImageTable?>(_cards);
        }
    }

    private async Task<ManacostImageTable?> RefreshAsync(HttpClient? http)
    {
        var saved = _cards;
        var expires = DateTime.MinValue;
        try
        {
            if (saved is null && File.Exists(cacheFile))
            {
                using var stream = File.OpenRead(cacheFile);
                saved = await JsonSerializer.DeserializeAsync<Dictionary<string, Media>>(stream).ConfigureAwait(false) is { } cards
                    ? new ManacostImageTable(cards)
                    : null;
                expires = File.GetLastWriteTimeUtc(cacheFile) + MaxAge;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Diag.Error("Manacost image catalogue cache could not be read", ex);
        }

        lock (_gate)
        {
            _cards = saved;
            _readDisk = true;
        }

        if (http is not null && !Isolation.On && (saved is null || DateTime.UtcNow >= expires))
        {
            try
            {
                var cards = await DownloadAsync(http).ConfigureAwait(false);
                saved = new ManacostImageTable(cards);
                expires = DateTime.UtcNow + MaxAge;
                await SaveAsync(cards).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException
                or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                Diag.Error("Manacost image catalogue could not be refreshed", ex);
            }
        }

        lock (_gate)
        {
            _cards = saved;
            _nextRefresh = expires > DateTime.UtcNow ? expires
                : http is null ? DateTime.MinValue : DateTime.UtcNow + RetryDelay;
        }

        return saved;
    }

    private static async Task<Dictionary<string, Media>> DownloadAsync(HttpClient http)
    {
        var first = await ReadPageAsync(http, 1, CancellationToken.None).ConfigureAwait(false);
        var pages = new Page[first.Pages];
        pages[0] = first;
        await Parallel.ForEachAsync(Enumerable.Range(2, first.Pages - 1), new ParallelOptions { MaxDegreeOfParallelism = 4 },
            async (page, token) =>
            {
                var next = await ReadPageAsync(http, page, token).ConfigureAwait(false);
                if (next.Pages != first.Pages || next.Total != first.Total)
                {
                    throw new JsonException("Manacost image catalogue changed during pagination.");
                }

                pages[page - 1] = next;
            }).ConfigureAwait(false);

        var cards = new Dictionary<string, Media>(first.Total, StringComparer.Ordinal);
        foreach (var page in pages)
        {
            foreach (var card in page.Cards)
            {
                if (!cards.TryAdd(card.Id, card.Own))
                {
                    throw new JsonException("Duplicate card in the Manacost image catalogue.");
                }
            }
        }

        if (cards.Count != first.Total)
        {
            throw new JsonException("Incomplete Manacost image catalogue.");
        }

        foreach (var card in pages.SelectMany(static page => page.Cards))
        {
            if (card.GoldenId is { Length: > 0 } id && (card.Golden256 is not null || card.Golden512 is not null))
            {
                var golden = cards.GetValueOrDefault(id) ?? new Media(null, null, null, null, null);
                cards[id] = golden with
                {
                    Render256 = golden.Render256 ?? card.Golden256,
                    Render512 = golden.Render512 ?? card.Golden512,
                };
            }
        }

        return cards;
    }

    private static async Task<Page> ReadPageAsync(HttpClient http, int page, CancellationToken token)
    {
        var url = FormattableString.Invariant($"{Origin}/v1/cards?page={page}&per_page={PageSize}");
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        await response.Content.LoadIntoBufferAsync(MaxPageBytes, timeout.Token).ConfigureAwait(false);
        using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: timeout.Token).ConfigureAwait(false);
        var root = json.RootElement;
        var paging = Property(root, "pagination");
        var total = Number(paging, "total");
        var pages = Number(paging, "total_pages");
        var rows = Property(root, "data");
        if (pages is < 1 or > MaxPages || page > pages || total < 1 || pages != (total - 1) / PageSize + 1
            || Number(paging, "page") != page || rows.ValueKind != JsonValueKind.Array
            || rows.GetArrayLength() != Math.Min(PageSize, total - (page - 1) * PageSize))
        {
            throw new JsonException("Invalid pagination in the Manacost image catalogue.");
        }

        var cards = rows.EnumerateArray().Select(static card =>
        {
            var id = String(card, "id") ?? throw new JsonException("Manacost card has no ID.");
            var bg = Property(card, "battlegrounds");
            var goldenId = String(bg, "golden_card_id");
            var images = Property(card, "images");
            var renders = Property(card, "renders");
            var normal = Property(renders, "normal");
            var golden = Property(renders, "golden");
            var isGolden = Property(bg, "golden").ValueKind == JsonValueKind.True;
            var own = isGolden ? golden : normal;
            // images.tile already prints the Russian title and mana cost over the art.
            var media = new Media(
                ImageUrl(images, "horizontal") ?? ImageUrl(images, "horizontal_2x"),
                ImageUrl(images, "crop"), ImageUrl(images, "art"), RenderUrl(own, "256"), RenderUrl(own, "512"));
            return new Card(id, media, goldenId, RenderUrl(golden, "256"), RenderUrl(golden, "512"));
        }).ToArray();
        return new Page(total, pages, cards);
    }

    private async Task SaveAsync(Dictionary<string, Media> cards)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(cacheFile)!);
        var temp = $"{cacheFile}.{Guid.NewGuid():N}.tmp";
        try
        {
            var stream = File.Create(temp);
            await using (stream.ConfigureAwait(false))
            {
                await JsonSerializer.SerializeAsync(stream, cards, CacheJson).ConfigureAwait(false);
            }

            File.Move(temp, cacheFile, overwrite: true);
        }
        finally
        {
            CardImageFiles.TryDelete(temp);
        }
    }

    private static string? ImageUrl(JsonElement parent, string key) =>
        String(parent, key) ?? String(Property(parent, key), "url");

    private static string? RenderUrl(JsonElement render, string size) =>
        ImageUrl(render, size) ?? (size == "256" ? ImageUrl(render, "512") : null) ?? ImageUrl(render, "full");

    private static JsonElement Property(JsonElement parent, string key) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(key, out var value) ? value : default;

    private static string? String(JsonElement parent, string key) =>
        Property(parent, key) is { ValueKind: JsonValueKind.String } element ? element.GetString() : null;

    private static int Number(JsonElement parent, string key) =>
        Property(parent, key) is { ValueKind: JsonValueKind.Number } element && element.TryGetInt32(out var n) ? n : 0;

    private sealed record Page(int Total, int Pages, Card[] Cards);

    private sealed record Card(string Id, Media Own, string? GoldenId, string? Golden256, string? Golden512);

    internal sealed record Media(string? Horizontal, string? Crop, string? Art, string? Render256, string? Render512);
}
