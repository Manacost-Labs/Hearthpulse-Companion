using Hearthpulse.UI.Controls;

namespace Hearthpulse.Tests;

/// <summary>
/// The banner's text column and its actions (owner, 2026-12-17: the match page's five labelled toolbar buttons ran off the
/// banner's right edge): the actions keep their width, the text gives way down to a floor, past it the actions go under
/// the subtitle. The rule is shared by both apps (Presentation/Controls/PageBannerLayout.cs).
/// </summary>
public sealed class PageBannerLayoutTests
{
    [Fact]
    public void Small_actions_leave_the_text_its_whole_share()
    {
        // A page's mode switch: plenty of room beside the text.
        Assert.Equal((430.0, false), PageBannerLayout.Fit(430.6, 896, 180, narrow: false));
        Assert.Equal((430.0, false), PageBannerLayout.Fit(430.6, 896, 0, narrow: false));
    }

    [Fact]
    public void Wide_actions_take_room_from_the_text_down_to_the_floor()
    {
        // The match toolbar at 1260: 896 inside the padding, 520 of buttons, 8 between.
        var (text, below) = PageBannerLayout.Fit(430, 896, 520, narrow: false);
        Assert.False(below);
        Assert.Equal(368, text);
        Assert.True(text + PageBannerLayout.Gap + 520 <= 896);
    }

    [Fact]
    public void Actions_that_would_squeeze_the_text_under_the_floor_go_under_the_subtitle()
    {
        // At 1040: 676 inside, so the text would keep 148 beside the toolbar.
        Assert.Equal((324.0, true), PageBannerLayout.Fit(324.4, 676, 520, narrow: false));
        Assert.Equal(PageBannerLayout.MinText, PageBannerLayout.Fit(400, 520 + PageBannerLayout.Gap + PageBannerLayout.MinText, 520, narrow: false).Text);
        Assert.True(PageBannerLayout.Fit(400, 520 + PageBannerLayout.Gap + PageBannerLayout.MinText - 1, 520, narrow: false).Below);
    }

    [Fact]
    public void A_narrow_banner_always_puts_its_actions_under_the_subtitle()
    {
        Assert.Equal((300.0, true), PageBannerLayout.Fit(300, 560, 60, narrow: true));
        Assert.Equal((0.0, true), PageBannerLayout.Fit(-5, 100, 60, narrow: true));
    }

    [Theory]
    [InlineData("src/Hearthpulse.App/Main/MainLook.xaml", "ActionsBelow")]
    [InlineData("src/Hearthpulse.UI/Themes/Theme.axaml", "^:below /template/ ContentPresenter#PART_Actions")]
    public void Both_templates_give_the_actions_an_auto_column_and_move_them_by_the_shared_rule(string file, string below)
    {
        var text = File.ReadAllText(Path.Combine(RepoFiles.Root, file));
        Assert.Contains(below, text, StringComparison.Ordinal);
        Assert.DoesNotContain("^:tight /template/ ContentPresenter#PART_Actions", text, StringComparison.Ordinal);
        var body = text[text.IndexOf("PART_Body", StringComparison.Ordinal)..];
        body = body[..body.IndexOf("PART_Text", StringComparison.Ordinal)];
        Assert.Matches(@"(ColumnDefinitions=""\*,Auto"")|(Width=""\*"" />\s*<ColumnDefinition Width=""Auto"")", body);
    }
}
