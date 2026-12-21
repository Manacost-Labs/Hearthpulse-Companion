using System.Text.Json;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Stats;

namespace Hearthpulse.Core.Api;

/// <summary>This week's Tavern Brawl class win rates and top decks from Hearthpulse data (docs/brawl.md).</summary>
public sealed partial class HearthpulseData
{
    /// <summary>HSGuru's Brawl archetypes over all ranks: <c>total_games</c>, <c>items[]</c> {archetype, winrate, popularity, games}.</summary>
    internal const string BrawlMetaPath = "v1/hsguru/brawl/meta";

    /// <summary>HSGuru's Brawl decklists over all ranks: <c>items[]</c> {title, class, deck_code, win_rate, games}.</summary>
    internal const string BrawlDecksPath = "v1/hsguru/brawl/decks";

    private const string BrawlCacheName = "hsguru-brawl-meta.json";
    private const string BrawlDecksCacheName = "hsguru-brawl-decks.json";

    private static readonly string[] FormatPrefixes = ["XL STD ", "XL WLD ", "STD ", "WLD ", "XL "];

    /// <summary>The Brawl by class; <see cref="BrawlMeta.Empty"/> when the server and the cache have nothing. Never throws.</summary>
    public async Task<BrawlMeta> LoadBrawlMetaAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var doc = await FetchAsync(BrawlMetaPath, BrawlCacheName, cancellationToken).ConfigureAwait(false);
            var meta = doc is null ? BrawlMeta.Empty : Read(() => ParseBrawlMeta(Data(doc)), "brawl meta", BrawlMeta.Empty);
            // The cache file is written on each fetch: its time is when the numbers came.
            var file = new FileInfo(Path.Combine(_cacheDirectory, BrawlCacheName));
            return ReferenceEquals(meta, BrawlMeta.Empty) || !file.Exists ? meta : meta with { FetchedAt = file.LastWriteTimeUtc };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return BrawlMeta.Empty;
        }
    }

    /// <summary>Top Brawl decklists with validated deck codes; empty when neither the server nor the cache has any. Never throws.</summary>
    public async Task<IReadOnlyList<BrawlDeckStat>> LoadBrawlDecksAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var doc = await FetchAsync(BrawlDecksPath, BrawlDecksCacheName, cancellationToken).ConfigureAwait(false);
            return doc is null ? [] : Read(() => ParseBrawlDecks(Data(doc)), "brawl decks", new List<BrawlDeckStat>());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return [];
        }
    }

    /// <summary>Parses <c>v1/hsguru/brawl/meta</c>'s <c>data</c>; rates arrive in percent.</summary>
    internal static BrawlMeta ParseBrawlMeta(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object)
        {
            return BrawlMeta.Empty;
        }

        var archetypes = Items(data.TryGetProperty("items", out var items) ? items : default)
            // An archetype without a name or win rate still counts its games (as games no class could be told for).
            .Select(i => Num(i, "games") is { } games
                ? new BrawlArchetype(Str(i, "archetype") ?? string.Empty, Num(i, "winrate"), Num(i, "popularity") ?? 0, (int)games)
                : null)
            .OfType<BrawlArchetype>()
            .ToList();
        return BrawlStats.ByClass(archetypes, (int)(Num(data, "total_games") ?? 0));
    }

    /// <summary>Parses <c>v1/hsguru/brawl/decks</c>'s <c>data</c>; validates deck codes and orders by sample size then win rate.</summary>
    internal static List<BrawlDeckStat> ParseBrawlDecks(JsonElement data)
    {
        var listElement = data.ValueKind == JsonValueKind.Array ? data
            : data.ValueKind == JsonValueKind.Object && data.TryGetProperty("items", out var items) ? items
            : data.ValueKind == JsonValueKind.Object && data.TryGetProperty("decks", out var decks) ? decks
            : default;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var parsedDecks = new List<BrawlDeckStat>();
        foreach (var item in Items(listElement))
        {
            var rawCode = (Str(item, "deck_code") ?? Str(item, "deckstring") ?? Str(item, "code") ?? string.Empty).Trim();
            if (rawCode.Length == 0 || DeckString.TryDecode(rawCode) is not { CardCount: > 0 } decoded || !seen.Add(decoded.Code))
            {
                continue;
            }

            var rawTitle = (Str(item, "title") ?? Str(item, "archetype") ?? string.Empty).Trim();
            var title = CleanBrawlDeckTitle(rawTitle);
            var playerClass = ManacostArticles.ClassFromSlugOrText(Str(item, "class") ?? Str(item, "player_class"), rawTitle)
                ?? ManacostArticles.HeroClassFromDbfId(decoded.HeroDbfIds.FirstOrDefault())
                ?? ArchetypeNames.ClassOf(rawTitle)
                ?? string.Empty;
            var games = Math.Max(0, (int)(Num(item, "games") ?? 0));
            var rawRate = Num(item, "win_rate") ?? Num(item, "winrate");
            double? winRate = rawRate is { } rate ? (rate > 1 ? rate / 100.0 : rate) : null;
            parsedDecks.Add(new BrawlDeckStat(title, playerClass, decoded.Code, winRate, games, decoded.CardCount));
        }

        return [.. parsedDecks.OrderByDescending(d => d.Games).ThenByDescending(d => d.WinRate ?? 0)];
    }

    internal static string CleanBrawlDeckTitle(string title)
    {
        var trimmed = title.Trim();
        foreach (var prefix in FormatPrefixes)
        {
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return trimmed[prefix.Length..].Trim();
            }
        }

        return trimmed;
    }
}
