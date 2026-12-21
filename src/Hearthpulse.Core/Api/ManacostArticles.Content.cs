using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Constructed;

namespace Hearthpulse.Core.Api;

public sealed partial class ManacostArticles
{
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
}
