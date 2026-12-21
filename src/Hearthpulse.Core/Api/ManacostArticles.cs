using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;

namespace Hearthpulse.Core.Api;

/// <summary>One Brawl deck parsed from an hs-manacost.ru post: plain title, Hearthstone class key, format, card count and validated deck code.</summary>
public sealed record ManacostDeck(string Title, string? Class, string Format, int CardCount, string Code);

/// <summary>One article of hs-manacost.ru: plain text title and teaser, the post's date, its link and cover (both on the site).</summary>
public sealed record ManacostArticle(string Title, string Excerpt, DateTime Date, Uri Link, Uri? Cover)
{
    /// <summary>The cover downloaded into the cache folder (the views show a local file), or null.</summary>
    public string? CoverFile { get; init; }

    /// <summary>True when this entry was parsed with <c>content.rendered</c> support (older cache files lack rules and decks).</summary>
    public bool ContentParsed { get; init; }

    /// <summary>Short Brawl name extracted from the post title (e.g. "Битва зомбозверей", "2 на 2"), or empty.</summary>
    public string BrawlName { get; init; } = string.Empty;

    /// <summary>Concise 1-2 sentence Brawl description from the post body, or empty.</summary>
    public string RulesSummary { get; init; } = string.Empty;

    /// <summary>Up to four concise rule bullets from the post body.</summary>
    public IReadOnlyList<string> RulePoints { get; init; } = [];

    /// <summary>True when the post explicitly states that players do not build a deck for this Brawl.</summary>
    public bool NoDeckNeeded { get; init; }

    /// <summary>True when the post states that the Brawl runs for two weeks.</summary>
    public bool TwoWeeks { get; init; }

    /// <summary>Validated deck codes embedded in the post body.</summary>
    public IReadOnlyList<ManacostDeck> Decks { get; init; } = [];

    /// <summary>Estimated EU/RU Wednesday 18:00 UTC changeover time for this Brawl.</summary>
    public DateTime EndsAtUtc => ManacostArticles.NextWednesdayChangeoverUtc(Date, TwoWeeks);
}

/// <summary>The site's article on this week's Tavern Brawl and, when there is one, its deck collection (docs/brawl.md).</summary>
public sealed record BrawlArticles(ManacostArticle? Main, ManacostArticle? Decks)
{
    public static BrawlArticles Empty { get; } = new(null, null);

    public bool HasAny => Main is not null || Decks is not null;
}

/// <summary>
/// The Tavern Brawl articles of hs-manacost.ru (the owner's site; WordPress REST, category "Потасовка", id 1036): the
/// newest weekly Brawl post as the week's article, its rules and embedded deck codes, and any separate Brawl deck
/// collection beside it. Cached on disk for <see cref="MaxAge"/>; offline, the cached list stands in. Only links and
/// covers on the site itself are kept. Never throws.
/// </summary>
/// <param name="cacheDirectory">Where the list is cached; the app's API cache folder by default (tests pass a scratch one).</param>
public sealed partial class ManacostArticles(HttpClient http, string? cacheDirectory = null)
{
    /// <summary>The site; every link and cover must be on it.</summary>
    public const string Host = "hs-manacost.ru";

    internal const string PostsUrl = "https://hs-manacost.ru/wp-json/wp/v2/posts?categories=1036&per_page=10&_fields=id,date,link,title,excerpt,content,featured_media";

    internal const string MediaUrl = "https://hs-manacost.ru/wp-json/wp/v2/media/{0}?_fields=source_url,media_details";

    internal const string CacheName = "manacost-brawl.json";

    /// <summary>How long the cached list is fresh.</summary>
    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(6);

    /// <summary>How long a list whose week's cover could not be downloaded is kept before asking again.</summary>
    public static readonly TimeSpan CoverRetry = TimeSpan.FromMinutes(20);

    /// <summary>A single-week Brawl article older than this is not current.</summary>
    public static readonly TimeSpan MaxCurrent = TimeSpan.FromDays(14);

    /// <summary>A two-week Brawl article older than this is not current.</summary>
    public static readonly TimeSpan MaxTwoWeekCurrent = TimeSpan.FromDays(16);

    /// <summary>A deck collection older than this is not shown.</summary>
    public static readonly TimeSpan MaxDecks = TimeSpan.FromDays(10);

    /// <summary>One request's limit: the page must not wait on a slow site.</summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>The largest cover kept (a mid-size JPEG is about 60 KB).</summary>
    internal const int MaxCover = 1024 * 1024;

    /// <summary>The longest teaser kept: one or two lines on the card.</summary>
    internal const int MaxExcerpt = 220;

    internal const int MaxRulesSummary = 240;
    internal const int MaxRuleBullet = 160;
    internal const int MaxRuleBullets = 4;
    internal const int MaxPostDecks = 12;

    private static readonly string[] WeekPrefixes =
    [
        "Потасовка недели",
        "Новая потасовка",
        "Предрелизная потасовка",
        "Героическая потасовка",
    ];

    private static readonly (string Token, string Class)[] RussianClassTokens =
    [
        ("рыцарь смерти", "DEATHKNIGHT"),
        ("рыцаря смерти", "DEATHKNIGHT"),
        ("рыцарю смерти", "DEATHKNIGHT"),
        ("охотник на демонов", "DEMONHUNTER"),
        ("охотника на демонов", "DEMONHUNTER"),
        ("чернокнижник", "WARLOCK"),
        ("разбойник", "ROGUE"),
        ("разбойниц", "ROGUE"),
        ("паладин", "PALADIN"),
        ("охотник", "HUNTER"),
        ("шаман", "SHAMAN"),
        ("друид", "DRUID"),
        ("жрец", "PRIEST"),
        ("воин", "WARRIOR"),
        ("маг", "MAGE"),
    ];

    private static readonly Dictionary<string, string> ClassSlugs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["voin"] = "WARRIOR",
        ["warrior"] = "WARRIOR",
        ["shaman"] = "SHAMAN",
        ["razbojnik"] = "ROGUE",
        ["rogue"] = "ROGUE",
        ["paladin"] = "PALADIN",
        ["oxotnik"] = "HUNTER",
        ["ohotnik"] = "HUNTER",
        ["hunter"] = "HUNTER",
        ["druid"] = "DRUID",
        ["chernoknizhnik"] = "WARLOCK",
        ["warlock"] = "WARLOCK",
        ["mag"] = "MAGE",
        ["mage"] = "MAGE",
        ["zhrec"] = "PRIEST",
        ["priest"] = "PRIEST",
        ["oxotnik-na-demonov"] = "DEMONHUNTER",
        ["ohotnik-na-demonov"] = "DEMONHUNTER",
        ["demonhunter"] = "DEMONHUNTER",
        ["demon-hunter"] = "DEMONHUNTER",
        ["rycar-smerti"] = "DEATHKNIGHT",
        ["deathknight"] = "DEATHKNIGHT",
        ["death-knight"] = "DEATHKNIGHT",
    };

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly string _cacheDirectory = cacheDirectory ?? Path.Combine(AppPaths.Cache, "api");

    /// <summary>Now (UTC), for the articles' age; tests set it.</summary>
    internal Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    [GeneratedRegex("<[^>]*>", RegexOptions.CultureInvariant)]
    private static partial Regex Tags { get; }

    /// <summary>Script and style blocks go whole: their text is not the post's.</summary>
    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1\s*>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Blocks { get; }

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces { get; }

    [GeneratedRegex(@"<p\b[^>]*>(.*?)</p>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Paragraphs { get; }

    [GeneratedRegex(@"<ul\b[^>]*>(.*?)</ul>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex UnorderedLists { get; }

    [GeneratedRegex(@"<li\b[^>]*>(.*?)</li>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ListItems { get; }

    [GeneratedRegex(@"data-code\s*=\s*[""']([^""']+)[""']", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DataCodes { get; }

    [GeneratedRegex(@"data-title\s*=\s*[""']([^""']+)[""']", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DataTitles { get; }

    [GeneratedRegex(@"data-class\s*=\s*[""']([^""']+)[""']", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DataClasses { get; }

    [GeneratedRegex(@"<h[234]\b[^>]*>(.*?)</h[234]>", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex Headings { get; }

    /// <summary>
    /// The week's article and deck collection. <paramref name="brawlName"/>, when known, picks the week's post whose title
    /// shares the most words with it. <see cref="BrawlArticles.Empty"/> when the site and the cache have nothing current.
    /// </summary>
    public async Task<BrawlArticles> LoadAsync(string? brawlName = null, CancellationToken cancellationToken = default)
    {
        try
        {
            var file = Path.Combine(_cacheDirectory, CacheName);
            var info = new FileInfo(file);
            var cached = info.Exists ? ReadCache(file) : null;
            var legacy = cached is not null && cached.Exists(a => !a.ContentParsed);
            var fresh = cached is not null && Select(cached, null, Clock()).Main is { Cover: not null, CoverFile: null } ? CoverRetry : MaxAge;
            if (cached is not null && !legacy && Clock() - info.LastWriteTimeUtc <= fresh)
            {
                return Select(cached, brawlName, Clock());
            }

            if (await FetchAsync(cancellationToken).ConfigureAwait(false) is { Count: > 0 } fetched)
            {
                Directory.CreateDirectory(_cacheDirectory);
                await HearthpulseData.WriteCacheAsync(file, JsonSerializer.Serialize(fetched, Json), cancellationToken).ConfigureAwait(false);
                DropOldCovers(fetched);
                return Select(fetched, brawlName, Clock());
            }

            return cached is null ? BrawlArticles.Empty : Select(cached, brawlName, Clock());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Diag.Info("hs-manacost.ru Brawl articles: " + ex.Message);
            return BrawlArticles.Empty;
        }
    }

    private async Task<List<ManacostArticle>?> FetchAsync(CancellationToken cancellationToken)
    {
        if (await GetAsync(PostsUrl, cancellationToken).ConfigureAwait(false) is not { } posts)
        {
            return null;
        }

        List<(ManacostArticle Article, int Media)> list;
        try
        {
            using var doc = JsonDocument.Parse(posts);
            list = ParsePosts(doc.RootElement);
        }
        catch (JsonException ex)
        {
            Diag.Info("hs-manacost.ru: the posts answer is not JSON (" + ex.Message + ")");
            return null;
        }

        if (list.Count == 0)
        {
            return null;
        }

        var chosen = Select(list.Select(p => p.Article).ToList(), null, Clock());
        var result = new List<ManacostArticle>(list.Count);
        foreach (var (article, media) in list)
        {
            var withCover = article;
            if (media > 0 && ReferenceEquals(article, chosen.Main)
                && await GetAsync(string.Format(CultureInfo.InvariantCulture, MediaUrl, media), cancellationToken).ConfigureAwait(false) is { } answer)
            {
                Uri? cover;
                try
                {
                    using var mediaDoc = JsonDocument.Parse(answer);
                    cover = ParseCover(mediaDoc.RootElement);
                }
                catch (JsonException)
                {
                    cover = null;
                }

                withCover = article with { Cover = cover, CoverFile = cover is null ? null : await DownloadCoverAsync(cover, media, cancellationToken).ConfigureAwait(false) };
            }

            result.Add(withCover);
        }

        return result;
    }

    private async Task<string?> DownloadCoverAsync(Uri cover, int media, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(cover.AbsolutePath).ToLowerInvariant();
        if (extension is not (".jpg" or ".jpeg" or ".png" or ".webp"))
        {
            extension = ".jpg";
        }

        var file = Path.Combine(_cacheDirectory, string.Create(CultureInfo.InvariantCulture, $"manacost-cover-{media}{extension}"));
        if (File.Exists(file))
        {
            return file;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            using var response = await http.GetAsync(cover, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > MaxCover || OnSite(response.RequestMessage?.RequestUri?.AbsoluteUri) is null)
            {
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
            if (bytes.Length is 0 or > MaxCover)
            {
                return null;
            }

            Directory.CreateDirectory(_cacheDirectory);
            var part = file + "." + Guid.NewGuid().ToString("N") + ".part";
            await File.WriteAllBytesAsync(part, bytes, timeout.Token).ConfigureAwait(false);
            try
            {
                File.Move(part, file);
            }
            catch (IOException) when (File.Exists(file))
            {
                File.Delete(part);
            }

            return file;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException
                                   || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            Diag.Info("hs-manacost.ru cover: " + ex.Message);
            return null;
        }
    }

    private async Task<string?> GetAsync(string url, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        try
        {
            using var response = await http.GetAsync(new Uri(url), timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                Diag.Info($"hs-manacost.ru: {(int)response.StatusCode} for {url}");
                return null;
            }

            if (OnSite(response.RequestMessage?.RequestUri?.AbsoluteUri) is null)
            {
                Diag.Info("hs-manacost.ru: redirected off the site, not read: " + url);
                return null;
            }

            return await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            Diag.Info("hs-manacost.ru: " + ex.Message);
            return null;
        }
    }

    /// <summary>WordPress posts (<c>title.rendered</c>, <c>excerpt.rendered</c>, <c>content.rendered</c>, <c>date</c>, <c>link</c>, <c>featured_media</c>); posts off the site are dropped.</summary>
    internal static List<(ManacostArticle Article, int Media)> ParsePosts(JsonElement root)
    {
        var posts = new List<(ManacostArticle, int)>();
        if (root.ValueKind != JsonValueKind.Array)
        {
            return posts;
        }

        foreach (var post in root.EnumerateArray())
        {
            if (post.ValueKind != JsonValueKind.Object
                || Rendered(post, "title") is not { } html || Plain(html) is not { Length: > 0 } title
                || OnSite(Text(post, "link")) is not { } link
                || !DateTime.TryParse(Text(post, "date"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var date))
            {
                continue;
            }

            var media = post.TryGetProperty("featured_media", out var m) && m.ValueKind == JsonValueKind.Number && m.TryGetInt32(out var id) ? id : 0;
            var excerpt = Cut(Rendered(post, "excerpt") ?? string.Empty, MaxExcerpt);
            var contentHtml = Rendered(post, "content") ?? string.Empty;
            var (rulesSummary, rulePoints, noDeckNeeded, twoWeeks, decks) = ParseContent(contentHtml);
            var article = new ManacostArticle(title, excerpt, date.ToUniversalTime(), link, null)
            {
                ContentParsed = true,
                BrawlName = ExtractBrawlName(title),
                RulesSummary = rulesSummary,
                RulePoints = rulePoints,
                NoDeckNeeded = noDeckNeeded,
                TwoWeeks = twoWeeks,
                Decks = decks,
            };
            posts.Add((article, media));
        }

        return posts;
    }

    /// <summary>The cover in a mid size (<c>medium_large</c>, else <c>medium</c>), never the original; null when it is off the site.</summary>
    internal static Uri? ParseCover(JsonElement media)
    {
        if (media.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (media.TryGetProperty("media_details", out var details) && details.ValueKind == JsonValueKind.Object
            && details.TryGetProperty("sizes", out var sizes) && sizes.ValueKind == JsonValueKind.Object)
        {
            foreach (var size in new[] { "medium_large", "td_696x0", "medium" })
            {
                if (sizes.TryGetProperty(size, out var s) && OnSite(Text(s, "source_url")) is { } url)
                {
                    return url;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// The newest weekly Brawl post (with a Brawl name: the one sharing most words with it), when still current; and the
    /// newest Brawl deck collection under <see cref="MaxDecks"/> old, not older than the week's post.
    /// </summary>
    internal static BrawlArticles Select(IReadOnlyList<ManacostArticle> posts, string? brawlName, DateTime now)
    {
        var weeks = posts.Where(p => IsWeeklyBrawlTitle(p.Title))
            .OrderByDescending(p => p.Date)
            .ToList();
        var main = brawlName is { Length: > 0 } name && weeks.MaxBy(p => SharedWords(p.Title, name)) is { } named && SharedWords(named.Title, name) > 0
            ? named
            : weeks.FirstOrDefault();
        if (main is not null && now - main.Date > (main.TwoWeeks ? MaxTwoWeekCurrent : MaxCurrent))
        {
            main = null;
        }

        var decks = posts.Where(p => !ReferenceEquals(p, main)
                                     && p.Title.Contains("колод", StringComparison.OrdinalIgnoreCase)
                                     && p.Title.Contains("потасовк", StringComparison.OrdinalIgnoreCase)
                                     && now - p.Date <= MaxDecks
                                     && (main is null || p.Date >= main.Date.AddDays(-1)))
            .MaxBy(p => p.Date);
        return main is null && decks is null ? BrawlArticles.Empty : new BrawlArticles(main, decks);
    }

    internal static bool IsWeeklyBrawlTitle(string title) =>
        WeekPrefixes.Any(prefix => title.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));

    internal static string ExtractBrawlName(string title)
    {
        if (!IsWeeklyBrawlTitle(title))
        {
            return string.Empty;
        }

        var colon = title.IndexOf(':', StringComparison.Ordinal);
        var part = (colon >= 0 ? title[(colon + 1)..] : title).Trim().TrimEnd('!', '.').Trim();
        if (part.Length >= 3 && part[0] == '«' && part[^1] == '»'
            && !part[1..^1].Contains('«', StringComparison.Ordinal) && !part[1..^1].Contains('»', StringComparison.Ordinal))
        {
            part = part[1..^1].Trim();
        }

        return part;
    }

    public static DateTime NextWednesdayChangeoverUtc(DateTime postDateUtc, bool twoWeeks = false)
    {
        var utc = postDateUtc.Kind == DateTimeKind.Utc ? postDateUtc : postDateUtc.ToUniversalTime();
        var daysUntilWednesday = ((int)DayOfWeek.Wednesday - (int)utc.DayOfWeek + 7) % 7;
        if (daysUntilWednesday == 0)
        {
            daysUntilWednesday = 7;
        }

        if (twoWeeks)
        {
            daysUntilWednesday += 7;
        }

        var endDay = utc.Date.AddDays(daysUntilWednesday);
        return new DateTime(endDay.Year, endDay.Month, endDay.Day, 18, 0, 0, DateTimeKind.Utc);
    }

    /// <summary>A link on the site over https (<c>hs-manacost.ru</c> or <c>www.hs-manacost.ru</c>, no other subdomain), else null.</summary>
    public static Uri? OnSite(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort
        && (uri.Host.Equals(Host, StringComparison.OrdinalIgnoreCase) || uri.Host.Equals("www." + Host, StringComparison.OrdinalIgnoreCase))
            ? uri
            : null;

    /// <summary>HTML to one line of plain text: script and style blocks and tags out, entities decoded once, spaces collapsed.</summary>
    internal static string Plain(string html) => Spaces.Replace(WebUtility.HtmlDecode(Tags.Replace(Blocks.Replace(html, " "), " ")), " ").Trim();

    internal static string? HeroClassFromDbfId(int dbfId) => dbfId switch
    {
        7 => "WARRIOR",
        1066 => "SHAMAN",
        930 => "ROGUE",
        671 => "PALADIN",
        31 => "HUNTER",
        274 => "DRUID",
        893 => "WARLOCK",
        637 => "MAGE",
        813 => "PRIEST",
        56550 => "DEMONHUNTER",
        78065 => "DEATHKNIGHT",
        _ => null,
    };

    internal static string? ClassFromSlugOrText(string? slug, string? text)
    {
        if (slug is { Length: > 0 } s && ClassSlugs.TryGetValue(s.Trim(), out var bySlug))
        {
            return bySlug;
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (ArchetypeNames.ClassOf(text) is { } english)
        {
            return english;
        }

        var lower = text.ToLowerInvariant();
        foreach (var (token, playerClass) in RussianClassTokens)
        {
            if (lower.Contains(token, StringComparison.Ordinal))
            {
                return playerClass;
            }
        }

        return null;
    }

    private static (string Summary, IReadOnlyList<string> Bullets, bool NoDeckNeeded, bool TwoWeeks, IReadOnlyList<ManacostDeck> Decks) ParseContent(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return (string.Empty, [], false, false, []);
        }

        var cleaned = Blocks.Replace(html, " ");
        var plainAll = Plain(cleaned);
        var twoWeeks = plainAll.Contains("две недели", StringComparison.OrdinalIgnoreCase);
        var decks = ParseDecks(cleaned);
        var noDeckNeeded = decks.Count == 0
            && (plainAll.Contains("не требуется собирать колоду", StringComparison.OrdinalIgnoreCase)
                || plainAll.Contains("не нужно собирать колоду", StringComparison.OrdinalIgnoreCase)
                || plainAll.Contains("не нужно составлять колоду", StringComparison.OrdinalIgnoreCase)
                || plainAll.Contains("колоду собирать не нужно", StringComparison.OrdinalIgnoreCase)
                || plainAll.Contains("собирать колоду не нужно", StringComparison.OrdinalIgnoreCase));

        var summary = string.Empty;
        var descriptionEnd = 0;
        foreach (Match p in Paragraphs.Matches(cleaned))
        {
            var line = Plain(p.Groups[1].Value);
            if (line.Length == 0 || IsPromoLine(line))
            {
                continue;
            }

            const string marker = "Описание потасовки";
            var idx = line.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
            {
                var after = line[(idx + marker.Length)..].TrimStart(' ', ':', '—', '-');
                summary = CutPlain(after, MaxRulesSummary);
                descriptionEnd = p.Index + p.Length;
                break;
            }

            if (summary.Length == 0 && line.Length >= 35)
            {
                summary = CutPlain(line, MaxRulesSummary);
            }
        }

        var firstDeckIndex = DataCodes.Match(cleaned) is { Success: true } firstCode ? firstCode.Index : cleaned.Length;
        var bullets = new List<string>();
        foreach (Match ul in UnorderedLists.Matches(cleaned))
        {
            if (ul.Index < descriptionEnd || ul.Index >= firstDeckIndex)
            {
                continue;
            }

            foreach (Match li in ListItems.Matches(ul.Groups[1].Value))
            {
                var item = NormalizePunctuation(Plain(li.Groups[1].Value).TrimEnd(';', ' '));
                if (item.Length < 8 || IsPromoLine(item) || IsCardListLine(item))
                {
                    continue;
                }

                if (char.IsLower(item[0]))
                {
                    item = char.ToUpper(item[0], CultureInfo.InvariantCulture) + item[1..];
                }

                bullets.Add(CutPlain(item, MaxRuleBullet));
                if (bullets.Count >= MaxRuleBullets)
                {
                    break;
                }
            }

            if (bullets.Count > 0)
            {
                break;
            }
        }

        return (summary, bullets, noDeckNeeded, twoWeeks, decks);
    }

    private static List<ManacostDeck> ParseDecks(string cleanedHtml)
    {
        var decks = new List<ManacostDeck>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var prevEnd = 0;
        foreach (Match m in DataCodes.Matches(cleanedHtml))
        {
            var rawCode = WebUtility.HtmlDecode(m.Groups[1].Value).Trim();
            if (DeckString.TryDecode(rawCode) is not { CardCount: > 0 } decoded || !seen.Add(decoded.Code))
            {
                prevEnd = m.Index + m.Length;
                continue;
            }

            var windowStart = Math.Max(prevEnd, m.Index - 2800);
            var slice = cleanedHtml[windowStart..m.Index];
            prevEnd = m.Index + m.Length;

            var title = LastMatchText(DataTitles, slice) ?? LastHeadingText(slice) ?? string.Empty;
            var slug = LastMatchText(DataClasses, slice);
            var playerClass = HeroClassFromDbfId(decoded.HeroDbfIds.FirstOrDefault()) ?? ClassFromSlugOrText(slug, title);
            decks.Add(new ManacostDeck(title, playerClass, decoded.Format, decoded.CardCount, decoded.Code));
            if (decks.Count >= MaxPostDecks)
            {
                break;
            }
        }

        return decks;
    }

    private static string NormalizePunctuation(string text) =>
        text.Replace(" :", ":", StringComparison.Ordinal)
            .Replace(" ,", ",", StringComparison.Ordinal)
            .Replace(" ;", ";", StringComparison.Ordinal);

    private static string? LastMatchText(Regex regex, string slice)
    {
        var matches = regex.Matches(slice);
        if (matches.Count == 0)
        {
            return null;
        }

        var text = Plain(matches[^1].Groups[1].Value);
        return text.Length > 0 ? text : null;
    }

    private static string? LastHeadingText(string slice)
    {
        var matches = Headings.Matches(slice);
        for (var i = matches.Count - 1; i >= 0; i--)
        {
            var text = Plain(matches[i].Groups[1].Value);
            if (text.Length > 0 && !text.StartsWith("Описание", StringComparison.OrdinalIgnoreCase))
            {
                return text;
            }
        }

        return null;
    }

    private static bool IsPromoLine(string line) =>
        line.Contains("telegram", StringComparison.OrdinalIgnoreCase)
        || line.Contains("телеграм", StringComparison.OrdinalIgnoreCase)
        || line.Contains("вконтакте", StringComparison.OrdinalIgnoreCase)
        || line.Contains("подписывайтесь", StringComparison.OrdinalIgnoreCase)
        || line.Contains("наш чат", StringComparison.OrdinalIgnoreCase);

    private static bool IsCardListLine(string line) =>
        line.EndsWith("х2", StringComparison.OrdinalIgnoreCase)
        || line.EndsWith("×2", StringComparison.OrdinalIgnoreCase)
        || line.EndsWith("x2", StringComparison.OrdinalIgnoreCase)
        || line.EndsWith("х1", StringComparison.OrdinalIgnoreCase)
        || line.EndsWith("×1", StringComparison.OrdinalIgnoreCase);

    private static string Cut(string html, int maxLength) => CutPlain(Plain(html).Replace("[…]", "…", StringComparison.Ordinal), maxLength);

    private static string CutPlain(string text, int maxLength)
    {
        if (text.Length <= maxLength)
        {
            return text;
        }

        var length = maxLength - 1;
        if (char.IsHighSurrogate(text[length - 1]))
        {
            length--;
        }

        return string.Concat(text.AsSpan(0, length).TrimEnd(), "…");
    }

    private void DropOldCovers(List<ManacostArticle> kept)
    {
        var keep = kept.Select(a => a.CoverFile).OfType<string>().Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in Directory.EnumerateFiles(_cacheDirectory, "manacost-cover-*"))
        {
            if (!keep.Contains(Path.GetFileName(file)))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Diag.Info("hs-manacost.ru: an old cover stays: " + ex.Message);
                }
            }
        }
    }

    private static int SharedWords(string title, string name)
    {
        static HashSet<string> Words(string s) => s.ToLowerInvariant()
            .Split([' ', ',', '.', ':', '!', '?', '«', '»', '"', '-', '—'], StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length >= 4).ToHashSet(StringComparer.Ordinal);
        var words = Words(name);
        return Words(title).Count(words.Contains);
    }

    private static string? Rendered(JsonElement post, string name) =>
        post.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.Object ? Text(e, "rendered") : null;

    private static string? Text(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static List<ManacostArticle>? ReadCache(string file)
    {
        try
        {
            var list = JsonSerializer.Deserialize<List<ManacostArticle>>(File.ReadAllText(file), Json);
            return list?.Where(a => a.Title is { Length: > 0 } && OnSite(a.Link?.AbsoluteUri) is not null)
                .Select(a => a with
                {
                    Cover = OnSite(a.Cover?.AbsoluteUri),
                    CoverFile = a.CoverFile is { } f && File.Exists(f) ? f : null,
                    RulePoints = a.RulePoints ?? [],
                    Decks = (a.Decks ?? []).Where(d => DeckString.TryDecode(d.Code) is { CardCount: > 0 }).ToList(),
                })
                .ToList();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Diag.Info("hs-manacost.ru cache unreadable: " + ex.Message);
            return null;
        }
    }
}
