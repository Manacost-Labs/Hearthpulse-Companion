using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Hearthpulse.UI.Controls;

namespace Hearthpulse.Tests;

/// <summary>
/// The main window's plate in both UIs: one frame and no hero behind the pages, no gold rules in the sidebar and the
/// headings, card edges in the border tone, popups and share pictures with a rim of their own.
/// </summary>
public sealed class MainWindowPlateTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    private const string WpfTheme = "src/Hearthpulse.App/Themes/Theme.xaml";
    private const string AvaloniaTheme = "src/Hearthpulse.UI/Themes/Theme.axaml";
    private const string WpfWindow = "src/Hearthpulse.App/Main/MainWindow.xaml";
    private const string AvaloniaWindow = "src/Hearthpulse.UI/Main/MainView.axaml";

    /// <summary>The window no longer draws a hero, an inner frame or the stone; the tokens that drew them are gone.</summary>
    [Fact]
    public void The_window_draws_one_frame_and_no_hero_of_its_own()
    {
        string[] gone = ["PageFrame", "PageStone", "PageVignette", "PageShade", "PageGlowMask", "PageHeroFloor", "PageLayer", "pageLayer"];
        foreach (var file in new[] { WpfWindow, AvaloniaWindow, WpfTheme, AvaloniaTheme, "src/Hearthpulse.App/Main/MainLook.xaml", "src/Hearthpulse.UI/Main/MainLook.axaml" })
        {
            var text = Read(file);
            Assert.All(gone, key => Assert.DoesNotContain(key, text, StringComparison.Ordinal));
        }

        foreach (var window in new[] { WpfWindow, AvaloniaWindow })
        {
            var plates = Load(window).Descendants().Where(e => (string?)e.Attribute("BorderBrush") == "{StaticResource ContentEdge}").ToList();
            Assert.Equal("{StaticResource RadiusLarge}", (string?)Assert.Single(plates).Attribute("CornerRadius"));
        }
    }

    /// <summary>The sidebar's "Modes" and "Library" groups are a label only, no gold rule.</summary>
    [Theory]
    [InlineData(WpfWindow)]
    [InlineData(AvaloniaWindow)]
    public void Navigation_groups_have_no_rule(string window)
    {
        var groups = Load(window).Descendants().Where(e => e.Name.LocalName == "Grid"
            && ((string?)e.Attribute("Style") == "{StaticResource NavGroup}" || ((string?)e.Attribute("Classes"))?.Split(' ').Contains("navGroup") == true)).ToList();
        Assert.Equal(2, groups.Count);
        Assert.All(groups, g => Assert.DoesNotContain(g.Descendants(), e => e.Name.LocalName == "Wave"));
    }

    /// <summary>A card's edge is the Border tone in both themes, one solid brush, no gold gradient; the fill is opaque.</summary>
    [Theory]
    [InlineData(WpfTheme)]
    [InlineData(AvaloniaTheme)]
    public void Card_edges_are_the_border_tone(string theme)
    {
        var root = Load(theme);
        var edge = Keyed(root, "CardEdge");
        Assert.Equal("SolidColorBrush", edge.Name.LocalName);
        Assert.Equal("{StaticResource BorderColor}", (string?)edge.Attribute("Color"));
        Assert.All(Keyed(root, "CardFill").Elements(), stop => Assert.StartsWith("#FF", (string)stop.Attribute("Color")!, StringComparison.Ordinal));
    }

    /// <summary>
    /// A section heading (not centered) is its glyph and its title and nothing after: measured with room to spare it asks
    /// for the icon, the 8 gap and the title only; its code draws the rules only in the centered variant. Graphite (the
    /// mockup's card captions) made the title semibold in the UI font at the size plus 1 and the glyph an inline mark of the
    /// size plus 3, without the cookie (was a bold display title and a cookie of 2.3 times the size, 10 before the title).
    /// </summary>
    [Fact]
    public void A_heading_is_its_icon_and_title_without_a_rule() => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            const string Text = "Где вы финишируете";
            var title = new FormattedText(Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold), 14, Brushes.Black).Width;
            var plain = new Ornament { Text = Text, Size = 13 };
            var iconed = new Ornament { Text = Text, Size = 13, Icon = "\U000F012A" };
            var window = new Window { Width = 900, Height = 120, Content = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { plain, iconed } } };
            window.Resources["DisplayFont"] = FontFamily.Default;
            window.Resources["UiFont"] = FontFamily.Default;
            window.Show();
            PageRowsPanelAvaloniaTests.Settle(window);

            Assert.Equal(title, plain.Bounds.Width, 1);
            Assert.Equal(title + Math.Round(13 + 3.0) + 8, iconed.Bounds.Width, 1);
            window.Close();
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }

        foreach (var code in new[] { "src/Hearthpulse.App/Controls/Ornament.cs", "src/Hearthpulse.UI/Controls/Ornament.cs" })
        {
            var source = Read(code);
            var centered = source.IndexOf("if (Centered)", source.IndexOf("Render(", StringComparison.Ordinal), StringComparison.Ordinal);
            var end = source.IndexOf("return;", centered, StringComparison.Ordinal);
            Assert.All(Regex.Matches(source, @"Wave\.Draw\(").Select(m => m.Index), at => Assert.InRange(at, centered, end));
            Assert.DoesNotContain("+ 48", source, StringComparison.Ordinal);
        }
    });

    /// <summary>
    /// Popups and the share pictures keep a rim of their own (PopupEdge): their edge
    /// is their only border. CardEdge, the Border tone, is for the main window's cards only. Graphite made the rim a flat
    /// 1 px line in the strong line tone (#6E4E2C in Tavern terms, #363D49 in Graphite) instead of the old gold gradient.
    /// </summary>
    [Fact]
    public void Popups_and_share_pictures_keep_their_own_edge()
    {
        foreach (var theme in new[] { WpfTheme, AvaloniaTheme })
        {
            var edge = Keyed(Load(theme), "PopupEdge");
            Assert.Equal("SolidColorBrush", edge.Name.LocalName);
            Assert.Equal("#6E4E2C", (string?)edge.Attribute("Color"));
        }

        var wpf = Load(WpfTheme).Elements().ToList();
        foreach (var target in new[] { "ToolTip", "ContextMenu", "ComboBox" })
        {
            var style = wpf.Single(e => e.Name.LocalName == "Style" && (string?)e.Attribute("TargetType") == target && e.Attribute(X + "Key") is null);
            Assert.Contains(style.Descendants(), e => (string?)e.Attribute("BorderBrush") == "{StaticResource PopupEdge}");
        }

        var avalonia = Load(AvaloniaTheme).Elements().ToList();
        foreach (var selector in new[] { "ToolTip", "FlyoutPresenter.deckBuild" })
        {
            Assert.Equal("{StaticResource PopupEdge}", Setter(avalonia.Single(e => (string?)e.Attribute("Selector") == selector), "BorderBrush"));
        }

        foreach (var file in new[] { "src/Hearthpulse.App/Main/Share/ShareLook.xaml", "src/Hearthpulse.UI/Main/Share/ShareStyles.axaml", "src/Hearthpulse.App/Main/Match/MatchResources.xaml" })
        {
            var text = Read(file);
            Assert.DoesNotContain("CardEdge", text, StringComparison.Ordinal);
            Assert.Contains("PopupEdge", text, StringComparison.Ordinal);
        }

        // The counters' tooltip is a token plate without an edge; its render is dressed the same.
        Assert.Contains("FindResource(\"TierPlate\")", Read("src/Hearthpulse.App/DevRender.cs"), StringComparison.Ordinal);
    }

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoFiles.Root, relative));

    private static XElement Load(string relative) => XDocument.Load(Path.Combine(RepoFiles.Root, relative)).Root!;

    private static XElement Keyed(XElement root, string key) =>
        root.Descendants().Single(e => e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == key));

    /// <summary>The value a style's own setter gives <paramref name="property"/> (not its nested styles), or null.</summary>
    private static string? Setter(XElement style, string property) =>
        (string?)style.Elements().SingleOrDefault(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == property)?.Attribute("Value");
}
