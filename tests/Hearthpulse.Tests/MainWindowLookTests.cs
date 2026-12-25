using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.CardPool;
using Hearthpulse.Core.Stats;

namespace Hearthpulse.Tests;

/// <summary>
/// Main-window text and layout rules that hold in both UIs: deck names as the player reads them, one percent format,
/// and the page layout read from the XAML (no render: the checks run on the markup).
/// </summary>
public sealed class MainWindowLookTests
{
    [Theory]
    [InlineData("Рыцарь смерти3", "Рыцарь смерти 3")]
    [InlineData("Mage2", "Mage 2")]
    [InlineData("Deck123", "Deck 123")]
    [InlineData("Deck1234", "Deck1234")]
    [InlineData("Zoo 2", "Zoo 2")]
    [InlineData("R2D2", "R2D2")]
    [InlineData("XL7", "XL7")]
    [InlineData("2024", "2024")]
    [InlineData("Aggro Druid", "Aggro Druid")]
    [InlineData("", "")]
    public void Deck_names_get_the_space_Hearthstone_leaves_out_before_a_copy_number(string name, string expected) =>
        Assert.Equal(expected, DeckName.Display(name));

    [Fact]
    public void Percentages_follow_the_number_culture_everywhere()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
            var ru = 0.552.ToString("P1", CultureInfo.CurrentCulture);
            Assert.Equal(ru.Replace("55,2", "12,8"), new PoolMechanic("TAUNT", "Taunt", 3, 12.8).PercentText);
            Assert.EndsWith(0.5.ToString("P0", CultureInfo.CurrentCulture), BattlegroundsMeta.BracketLabel(50));

            CultureInfo.CurrentCulture = new CultureInfo("en-US");
            Assert.Equal("12.8%", new PoolMechanic("TAUNT", "Taunt", 3, 12.8).PercentText);
            Assert.Equal("top 50%", BattlegroundsMeta.BracketLabel(50));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void Both_main_windows_show_own_stats_only_on_battlegrounds_standard_and_wild()
    {
        var wpf = WithPages(Load("src/Hearthpulse.App/Main/MainWindow.xaml"), "src/Hearthpulse.App/Main/Pages", "*.xaml").ToList();
        var ava = WithPages(Load("src/Hearthpulse.UI/Main/MainView.axaml"), "src/Hearthpulse.UI/Main/Pages", "*.axaml").ToList();
        foreach (var markup in new[] { wpf, ava })
        {
            // The player's stats and their period, once each.
            foreach (var name in new[] { "CtStats", "CtPeriodBar", "BgStats", "BgPeriodBar" })
            {
                Assert.Single(markup, e => Named(e) == name);
            }

            // No community tab, tier list, MMR slice or tab row: those are on the site.
            Assert.DoesNotContain(markup, e => Named(e) is { } name && RemovedParts.Contains(name));
            Assert.DoesNotContain(markup, e => (string?)e.Attribute("GroupName") is "CtTab" or "BgTab" or "Bracket");
            Assert.DoesNotContain(markup, e => e.Name.LocalName is "ConstructedMetaView" or "BattlegroundsTiersView");
        }
    }

    private static readonly string[] RemovedParts =
        ["TabMine", "TabHeroes", "TabComps", "TabTrinkets", "TabCards", "TabMyDecks", "TabMetaTiers", "TabMetaDecks", "TabMetaMatchups", "CtMeta", "BgTiers", "BracketPicker", "BgOwnCard"];

    [Fact]
    public void Battlegrounds_hero_table_heads_show_only_over_rows_in_both_UIs()
    {
        foreach (var path in new[] { "src/Hearthpulse.App/Main/Stats/BattlegroundsStatsView.xaml", "src/Hearthpulse.UI/Main/Stats/BattlegroundsStatsView.axaml" })
        {
            var view = Load(path);
            var head = view.Descendants().Single(e => e.Name.LocalName == "TextBlock" && (string?)e.Attribute("Text") == "{i:Loc Stats.Bg.Hero}");
            var guarded = head.Ancestors().Any(a => ((string?)a.Attribute("Visibility") ?? (string?)a.Attribute("IsVisible"))?.Contains("BgHeroPerf") == true);
            Assert.True(guarded, path);
            var empty = view.Descendants().Single(e => (string?)e.Attribute("Text") == "{i:Loc Stats.Bg.NoHeroes}");
            Assert.Contains("BgHeroPerf", (string?)empty.Attribute("Visibility") ?? (string?)empty.Attribute("IsVisible"), StringComparison.Ordinal);
        }
    }

    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string? Named(XElement e) => (string?)e.Attribute(X + "Name") ?? (string?)e.Attribute("Name");

    /// <summary>
    /// A style of the Avalonia main view that picks an element by name reaches only the view's own names: an element moved
    /// into a page control (Main/Pages) keeps its name in the page's scope, so such a style is matched by a class instead
    /// ("Grid#PageHistory" silently stopped matching when the History grid moved and the name went to the page tag).
    /// A name after <c>/template/</c> is a part of a control's template (the theme's), not one of the view's names.
    /// </summary>
    [Fact]
    public void Main_view_styles_by_name_find_names_of_the_view_itself()
    {
        var view = Load("src/Hearthpulse.UI/Main/MainView.axaml");
        var elements = view.Descendants().Where(e => Named(e) is not null).Select(e => (e.Name.LocalName, Named(e)!)).ToHashSet();
        var selected = view.Descendants().Where(e => e.Name.LocalName == "Style")
            .SelectMany(e => ((string?)e.Attribute("Selector") ?? string.Empty).Split(','))
            .SelectMany(s => System.Text.RegularExpressions.Regex.Matches(s.Split("/template/")[0], @"(\w+)#(\w+)"))
            .Select(m => (m.Groups[1].Value, m.Groups[2].Value))
            .ToList();

        Assert.NotEmpty(elements);
        Assert.All(selected, pick => Assert.Contains(pick, elements));
    }

    /// <summary>The elements of a main window and of every page control in <paramref name="folder"/>.</summary>
    private static IEnumerable<XElement> WithPages(XElement window, string folder, string pattern) =>
        window.Descendants().Concat(Directory.EnumerateFiles(Path.Combine(RepoFiles.Root, folder), pattern)
            .SelectMany(f => XDocument.Load(f).Root!.Descendants()));

    /// <summary>CC BY 3.0 asks for the author of each glyph: every game-icons.net icon the app draws is credited, with its author, in each notice that ships.</summary>
    [Fact]
    public void Every_game_icons_glyph_is_credited_with_its_author_in_every_notice()
    {
        var data = File.ReadAllText(Path.Combine(RepoFiles.Root, "src/Hearthpulse.Presentation/Infrastructure/GameIconData.cs"));
        var glyphs = Regex.Matches(data, "\"(?<icon>[a-z-]+)\" by (?<author>\\w+) \\(https://game-icons\\.net/1x1/").ToList();
        Assert.Equal(Regex.Matches(data, "public const string ").Count, glyphs.Count);
        foreach (var notice in new[] { "THIRD-PARTY-NOTICES.txt", "installer/windows/notice.txt", "installer/windows/notice.ru.txt", "installer/linux/README.txt", "installer/macos/README.txt" })
        {
            var text = File.ReadAllText(Path.Combine(RepoFiles.Root, notice));
            Assert.Contains("game-icons.net", text, StringComparison.Ordinal);
            Assert.Contains("CC BY 3.0", text.Replace("CC-BY-3.0", "CC BY 3.0", StringComparison.Ordinal), StringComparison.Ordinal);
            Assert.All(glyphs, g =>
            {
                Assert.Contains($"\"{g.Groups["icon"].Value}\"", text, StringComparison.Ordinal);
                Assert.Contains(g.Groups["author"].Value, text, StringComparison.OrdinalIgnoreCase);
            });
        }
    }

    private static XElement Load(string relative) => XDocument.Load(Path.Combine(RepoFiles.Root, relative)).Root!;
}
