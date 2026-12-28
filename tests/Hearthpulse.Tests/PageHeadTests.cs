using System.Xml.Linq;

namespace Hearthpulse.Tests;

/// <summary>
/// The deck, card and match pages open with what they are about, not with a banner (docs/home-table.md), in both UIs: Back as
/// a round button, then the deck's cards on the stage, the card itself beside its name and text, or the game's table; no
/// heading of its own, no framed card, no gold rule.
/// </summary>
public sealed class PageHeadTests
{
    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Decks/DeckDetailsView.xaml", "Stage")]
    [InlineData("src/Hearthpulse.UI/Main/Decks/DeckDetailsView.axaml", "Stage")]
    [InlineData("src/Hearthpulse.App/Main/Cards/CardPageView.xaml", "CardHead")]
    [InlineData("src/Hearthpulse.UI/Main/Cards/CardPageView.axaml", "CardHead")]
    public void The_page_starts_with_Back_and_what_it_is_about_and_frames_nothing(string file, string head)
    {
        var root = Load(file);
        var back = root.Descendants().First(e => e.Name.LocalName == "Button");
        Assert.Equal("BackButton", NameOf(back));
        Assert.Equal("{Binding Back}", (string?)back.Attribute("Command"));
        Assert.Contains(back.Attributes(), a => a.Name.LocalName == "AutomationProperties.Name");
        var next = Significant(back.Parent!).Skip(1).First();
        Assert.Contains(next.DescendantsAndSelf(), e => NameOf(e) == head);

        Assert.DoesNotContain(root.Descendants(), e => e.Name.LocalName is "PageBanner" or "Ornament" or "Wave");
        Assert.DoesNotContain(root.Descendants(), e => (string?)e.Attribute("Style") is "{StaticResource Card}" or "{StaticResource RowBorder}" or "{StaticResource StatsRow}");
        Assert.DoesNotContain(root.Descendants(), e => ((string?)e.Attribute("Classes"))?.Split(' ').Contains("card") == true);
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Decks/DeckDetailsView.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/Decks/DeckDetailsView.axaml")]
    public void The_deck_has_one_rename_and_one_main_button(string file)
    {
        var root = Load(file);
        var actions = Significant(root.Descendants().Single(e => NameOf(e) == "DeckActions")).ToList();
        Assert.Equal(["RenameButton", "DeckImageButton"], actions.Select(NameOf));
        Assert.Equal("OnRename", (string?)actions[0].Attribute("Click"));
        Assert.Contains(actions[0].Attributes(), a => a.Name.LocalName == "AutomationProperties.Name" && a.Value == "{i:Loc Deck.Versions.Rename}");
        Assert.Single(root.Descendants(), e => (string?)e.Attribute("Style") == "{StaticResource PrimaryButton}" || (string?)e.Attribute("Classes") == "ghost primary");
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Decks/DeckDetailsView.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/Decks/DeckDetailsView.axaml")]
    public void The_deck_tables_share_one_place_headed_by_their_tabs(string file)
    {
        var root = Load(file);
        var head = Significant(root.Descendants().Single(e => NameOf(e) == "DeckTables")).First();
        var tabs = head.Descendants().Where(e => e.Name.LocalName == "RadioButton").Select(NameOf).ToList();
        Assert.Equal(["TabDeckMulligan", "TabDeckCards"], tabs);
        if (file.EndsWith(".axaml", StringComparison.Ordinal))
        {
            // Compact (420): the «Все столбцы» switch moves under the tabs instead of over them.
            Assert.Contains(head.Attributes(), a => a.Name.LocalName == "Tight.Below");
            Assert.All(head.Elements().Where(e => e.Name.LocalName == "CheckBox"), c => Assert.Null(c.Attributes().FirstOrDefault(a => a.Name.LocalName is "Grid.Column" or "Margin")));
        }
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Pages/ConstructedPageView.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/Pages/ConstructedPageView.axaml")]
    public void Your_decks_rows_have_no_meta_archetype_line(string file)
    {
        // Owner, 2026-12-07: «убери это» about the "Archetype · 53 % в мете" line under a deck's name.
        var text = File.ReadAllText(Path.Combine(RepoFiles.Root, file));
        Assert.DoesNotContain("{Binding Meta}", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Main.Ct.MetaTip", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Match/MatchHead.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/Match/MatchHead.axaml")]
    public void The_match_has_a_head_on_the_table_with_a_star_one_share_menu_and_the_3D_board(string file)
    {
        // The game's page opens with its table, not with a banner (docs/home-table.md): Back, the place, the game, its actions.
        var root = Load(file);
        Assert.DoesNotContain(root.Descendants(), e => e.Name.LocalName is "PageBanner" or "Ornament" or "Wave");
        var buttons = root.Descendants().Where(e => e.Name.LocalName == "Button").ToList();
        Assert.Equal(["BackButton", "HeadStar", "HeadShare", "HeadWatch", "HeadBackToTable"], buttons.Take(5).Select(NameOf));
        Assert.Equal("{Binding Watch3D}", (string?)buttons[3].Attribute("Command"));

        // The six buttons of the old toolbar but the star are the menu's entries: Board or Deck by the mode, Screenshot, File, the site.
        var menu = root.Descendants().Where(e => e.Name.LocalName == "MenuItem").ToList();
        Assert.Equal(["OnBoardImage", "{Binding CopyDeckCode}", "OnScreenshot", "{Binding ShareHeader}", "{Binding ViewHeaderInBrowser}"],
            menu.Select(i => (string?)i.Attribute("Click") ?? (string?)i.Attribute("Command")));
        Assert.All(menu, i => Assert.Contains(i.Attributes(), a => a.Name.LocalName == "IsEnabled"));

        // The status line, then the "only copy" question, under the head's row.
        var text = root.ToString();
        Assert.True(text.IndexOf("{Binding HeaderStatus,", StringComparison.Ordinal) is > 0 and var status
            && text.IndexOf("{Binding HeaderConfirming", StringComparison.Ordinal) > status);
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Cards/CardPageView.xaml")]
    [InlineData("src/Hearthpulse.UI/Main/Cards/CardPageView.axaml")]
    public void The_card_stands_beside_its_name_facts_and_text(string file)
    {
        var head = Load(file).Descendants().Single(e => NameOf(e) == "CardHead");
        var names = head.Descendants().Select(NameOf).OfType<string>().ToList();
        Assert.Equal(["CardFrame", "CardImage", "CardName", "CardFacts", "CardText"], names);
        Assert.Equal("{Binding Facts}", (string?)head.Descendants().Single(e => NameOf(e) == "CardFacts").Attribute("ItemsSource"));
    }

    /// <summary>The children that are elements of the page, not property elements such as <c>Border.IsVisible</c>.</summary>
    private static IEnumerable<XElement> Significant(XElement parent) => parent.Elements().Where(e => !e.Name.LocalName.Contains('.', StringComparison.Ordinal));

    private static string? NameOf(XElement e) => e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Name")?.Value;

    private static XElement Load(string relative) => XDocument.Load(Path.Combine(RepoFiles.Root, relative)).Root!;
}
