using System.IO.Compression;
using System.Text.Json;

namespace Hearthpulse.Core.Cards;

/// <summary>
/// Card metadata from HearthstoneJSON, supplemented by hsbg.cards (tavern tiers, text and current-patch pool
/// cards) and cached on disk per locale.
/// </summary>
public sealed partial class CardDb
{
    public const string Attribution = "Card data: HearthstoneJSON · hsbg.cards";

    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(2);

    private readonly Dictionary<string, Card> _byId;
    private readonly Dictionary<int, Card> _byDbf;

    private CardDb(string locale, IReadOnlyList<Card> cards, BgCardDb? supplement = null)
    {
        Locale = locale;
        BgCards = supplement ?? BgCardDb.Empty;
        // Sized up front: growing to 36 000 cards re-allocated the tables on the large object heap at every doubling,
        // and each of those allocations counts toward a gen2 collection (three of them during start-up).
        _byId = new Dictionary<string, Card>(cards.Count, StringComparer.OrdinalIgnoreCase);
        _byDbf = new Dictionary<int, Card>(cards.Count);
        foreach (var card in cards)
        {
            _byId[card.Id] = card;
            if (card.DbfId > 0)
            {
                _byDbf[card.DbfId] = card;
            }
        }

        BattlegroundsMinions = _byId.Values
            .Where(c => c.IsBattlegroundsPoolMinion && c.TechLevel > 0)
            .OrderBy(c => c.TechLevel).ThenBy(c => c.Name, StringComparer.CurrentCulture)
            .ToList();
        BattlegroundsSpells = _byId.Values
            .Where(c => c.IsBattlegroundsPoolSpell && c.TechLevel > 0)
            .OrderBy(c => c.TechLevel).ThenBy(c => c.Name, StringComparer.CurrentCulture)
            .ToList();
    }

    public static CardDb Empty { get; } = new("enUS", Array.Empty<Card>());

    public string Locale { get; }

    public int Count => _byId.Count;

    /// <summary>Every card, in no particular order.</summary>
    public IEnumerable<Card> All => _byId.Values;

    public IReadOnlyList<Card> BattlegroundsMinions { get; }

    public IReadOnlyList<Card> BattlegroundsSpells { get; }

    /// <summary>The hsbg.cards supplement behind <see cref="Attribution"/>, empty when unavailable.</summary>
    public BgCardDb BgCards { get; }

    public Card? Get(string? cardId) => cardId is { Length: > 0 } && _byId.TryGetValue(cardId, out var card) ? card : null;

    public Card? Get(int dbfId) => _byDbf.GetValueOrDefault(dbfId);

    public string NameOf(string? cardId) => Get(cardId)?.Name ?? cardId ?? string.Empty;

    /// <summary>
    /// Card name from the database, else <paramref name="fallback"/> (e.g. the name the client printed in the log),
    /// else the card id.
    /// </summary>
    public string NameOr(string? cardId, string? fallback) =>
        Get(cardId)?.Name is { Length: > 0 } name ? name
        : !string.IsNullOrEmpty(fallback) ? fallback
        : cardId ?? string.Empty;

    /// <summary>
    /// True when the card is in the current patch's Battlegrounds tavern pool (a pool minion or a tavern spell with
    /// a tier). Unknown cards count as available, so nothing is hidden while the card feeds have not loaded.
    /// </summary>
    public bool InBattlegroundsPool(string? cardId)
    {
        if (BattlegroundsMinions.Count == 0 && BattlegroundsSpells.Count == 0)
        {
            return true;
        }

        return Get(cardId) is { TechLevel: > 0 } card
            && (card.IsBattlegroundsPoolMinion || card.IsBattlegroundsPoolSpell);
    }

    /// <summary>
    /// Loads from cache, refreshing from the network when stale. Never throws, except <see cref="OperationCanceledException"/>
    /// once <paramref name="cancellationToken"/> is cancelled (a timeout is a failed download like any other).
    /// </summary>
    public static Task<CardDb> LoadAsync(string locale, HttpClient http, CancellationToken cancellationToken = default) =>
        // With a fresh cache nothing below awaits anything, so the whole parse (half a second, tens of MB) ran on the
        // caller's thread - the UI thread at start-up - and froze the window that had just appeared.
        Task.Run(() => LoadCoreAsync(locale, http, cancellationToken), CancellationToken.None);

    private static async Task<CardDb> LoadCoreAsync(string locale, HttpClient http, CancellationToken cancellationToken)
    {
        var cards = await LoadCardsAsync(locale, http, cancellationToken).ConfigureAwait(false);
        var supplement = await BgCardDb.LoadAsync(http, cancellationToken).ConfigureAwait(false);
        return new CardDb(locale, ApplySupplement(cards, supplement), supplement);
    }

    private static async Task<List<Card>> LoadCardsAsync(string locale, HttpClient http, CancellationToken cancellationToken)
    {
        var name = Path.Combine(AppPaths.Cache, $"cards.{locale}.json");
        var path = PackedCache.Named(name);
        var file = new FileInfo(path);
        if (!file.Exists || DateTime.UtcNow - file.LastWriteTimeUtc > MaxAge)
        {
            try
            {
                var url = $"https://api.hearthstonejson.com/v1/latest/{locale}/cards.json";
                return await DownloadAsync(http, url, locale, name, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or JsonException or InvalidDataException
                || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                Diag.Error("Card data download failed", ex);
            }
        }

        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            var stream = PackedCache.Open(path);
            await using var streamScope = stream.ConfigureAwait(false);
            return ParseList(stream);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Diag.Error("Card data unreadable", ex);
            return [];
        }
    }

    private static async Task<List<Card>> DownloadAsync(HttpClient http, string url, string locale, string name, CancellationToken cancellationToken)
    {
        // GetStreamAsync stops the HTTP timeout at the headers. Bound the body too.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(http.Timeout);
        var body = await http.GetStreamAsync(url, limit.Token).ConfigureAwait(false);
        await using var bodyScope = body.ConfigureAwait(false);
        var chunks = new CardChunks(38_000);
        long total = 0;
        // A full feed has ~37k cards and packs to 1.8-2.3 MiB at level 3. Reserve once so neither
        // the list nor the compressed copy grows through several large arrays on first launch.
        using var packed = new MemoryStream(3 * 1024 * 1024);
        using (var gzip = new GZipStream(packed, new ZLibCompressionOptions { CompressionLevel = 3 }, leaveOpen: true))
        {
            while (true)
            {
                var free = chunks.Free;
                var read = await body.ReadAtLeastAsync(free, free.Length, throwOnEndOfStream: false, limit.Token).ConfigureAwait(false);
                total += read;
                if (total > http.MaxResponseContentBufferSize)
                {
                    throw new HttpRequestException("Card data exceeds the HTTP response limit.");
                }

                gzip.Write(free.Span[..read]);
                if (chunks.Advance(read))
                {
                    break;
                }
            }
        }

        // A truncated or invalid array must never replace a usable cache.
        limit.Token.ThrowIfCancellationRequested();
        await PackedCache.ReplaceStoredAsync(name, packed.GetBuffer().AsMemory(0, (int)packed.Length), cancellationToken).ConfigureAwait(false);
        Diag.Info($"Card data refreshed ({locale}, {total:N0} bytes)");
        return chunks.Cards;
    }

    public static CardDb Parse(string locale, Stream json) => new(locale, ParseList(json));

    /// <summary>The cards with the hsbg.cards supplement laid over them, as <see cref="LoadAsync"/> builds them (tests).</summary>
    internal static CardDb Parse(string locale, Stream json, BgCardDb supplement) => new(locale, ApplySupplement(ParseList(json), supplement), supplement);

    /// <summary>Maps a hero skin to its base hero so stats aggregate across skins.</summary>
    public string BaseHeroId(string cardId)
    {
        var card = Get(cardId);
        if (card is { BattlegroundsSkinParentId: > 0 } && Get(card.BattlegroundsSkinParentId) is { } parent)
        {
            return parent.Id;
        }

        var skin = cardId.IndexOf("_SKIN_", StringComparison.Ordinal);
        return skin > 0 ? cardId[..skin] : cardId;
    }

    /// <summary>The rune types of <c>runeCost</c> ({"blood": 1, "frost": 0, "unholy": 2}) with a count above 0, upper case.</summary>
    internal static IReadOnlyList<string> RunesOf(JsonElement e)
    {
        if (!e.TryGetProperty("runeCost", out var cost) || cost.ValueKind != JsonValueKind.Object)
        {
            return Array.Empty<string>();
        }

        var runes = new List<string>(3);
        foreach (var rune in cost.EnumerateObject())
        {
            if (rune.Value.ValueKind == JsonValueKind.Number && rune.Value.TryGetInt32(out var count) && count > 0)
            {
                runes.Add(rune.Name.ToUpperInvariant());
            }
        }

        return runes;
    }
}
