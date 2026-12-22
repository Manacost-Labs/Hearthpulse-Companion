namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The Replay tab's native board (the fallback when WebView2 or the player is not there, docs/replay-3d.md): mana
/// crystals read from the side's mana, and both match views keep the drawn board (gems, hero frame, crystals, the lit
/// table) with no picture of the game's own frames.
/// </summary>
public sealed class MatchNativeBoardTests
{
    [Fact]
    public void The_native_board_draws_one_crystal_per_mana_lit_while_left_to_spend()
    {
        foreach (var crystals in new Func<string, IReadOnlyList<bool>>[] { Hearthpulse.App.Main.Match.MatchTableSide.CrystalsOf, Hearthpulse.UI.Main.Match.MatchTableSide.CrystalsOf })
        {
            Assert.Equal([true, true, true, false, false], crystals("3/5"));
            Assert.Equal([false, false], crystals("0/2"));
            Assert.Equal(10, crystals("12/14").Count);
            Assert.All(crystals("12/14"), Assert.True);
            Assert.Empty(crystals(""));
            Assert.Empty(crystals("0/0"));
            Assert.Empty(crystals("-"));
            Assert.Empty(crystals("a/b"));
        }
    }

    [Fact]
    public void Both_match_views_keep_the_drawn_native_board()
    {
        var root = Root();
        foreach (var (view, resources) in new[]
        {
            ("src/Hearthpulse.App/Main/Match/MatchView.xaml", "src/Hearthpulse.App/Main/Match/MatchResources.xaml"),
            ("src/Hearthpulse.UI/Main/Match/MatchView.axaml", "src/Hearthpulse.UI/Main/Match/MatchResources.axaml"),
        })
        {
            var page = File.ReadAllText(Path.Combine(root, view));
            Assert.Contains("BoardPlate", page, StringComparison.Ordinal);
            var templates = File.ReadAllText(Path.Combine(root, resources));
            Assert.Contains("{Binding Crystals}", templates, StringComparison.Ordinal);
            Assert.Contains("PoolStatAttackBar", templates, StringComparison.Ordinal);
            Assert.Contains("{Binding ArmorText}", templates, StringComparison.Ordinal);
            var minion = System.Xml.Linq.XDocument.Parse(templates).Root!.Elements()
                .Single(e => e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == "Minion"));
            var token = Assert.Single(minion.Descendants(), e => e.Name.LocalName == "MinionToken");
            Assert.Equal("{Binding Face}", (string?)token.Attribute("Face"));
            var cell = Assert.Single(minion.Elements(), e => e.Name.LocalName == "StackPanel");
            Assert.Contains(cell.Attributes(), a => a.Name.LocalName == "AutomationProperties.Name" && a.Value == "{Binding Tooltip}");
            // All artwork belongs to the token renderer. The cell owns targeting and accessible descriptions.
            Assert.DoesNotContain("BgKeywords", templates, StringComparison.Ordinal);
        }
    }

    /// <summary>The folder with <c>Hearthpulse.slnx</c>, found above this source file.</summary>
    private static string Root([System.Runtime.CompilerServices.CallerFilePath] string source = "")
    {
        var dir = Path.GetDirectoryName(source);
        while (dir is not null && !File.Exists(Path.Combine(dir, "Hearthpulse.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? throw new InvalidOperationException("Hearthpulse.slnx not found above " + source);
    }
}
