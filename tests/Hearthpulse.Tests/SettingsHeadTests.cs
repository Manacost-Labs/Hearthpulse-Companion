using System.Xml.Linq;

namespace Hearthpulse.Tests;

/// <summary>
/// The Settings page opens with its title like the other pages, no hero and no banner (the owner took both out on
/// 2026-12-25), and its cards keep to 780, in both UIs.
/// </summary>
public sealed class SettingsHeadTests
{
    private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/Pages/SettingsPage.xaml", "Level1")]
    [InlineData("src/Hearthpulse.UI/Main/MainView.axaml", "1")]
    public void Settings_opens_with_its_title_and_the_tabs_keep_to_780(string file, string level)
    {
        var root = XDocument.Load(Path.Combine(RepoFiles.Root, file)).Root!;
        var title = root.Descendants().Single(e => Named(e) == "SettingsTitle");
        Assert.Equal("{i:Loc Settings.Title}", (string?)title.Attribute("Text"));
        Assert.Equal(level, (string?)title.Attribute("AutomationProperties.HeadingLevel"));
        var tabs = root.Descendants().Single(e => Named(e) == "SettingsTabsArea");
        Assert.Contains(tabs.Ancestors(), a => (string?)a.Attribute("MaxWidth") == "780");
        Assert.True(title.IsBefore(tabs));
    }

    private static string? Named(XElement e) => (string?)e.Attribute(X + "Name") ?? (string?)e.Attribute("Name");
}
