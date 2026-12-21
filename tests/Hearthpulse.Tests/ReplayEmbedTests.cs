using System.Text.Json;
using Hearthpulse.Core.Replay3D;

namespace Hearthpulse.Tests;

/// <summary>
/// The player's page as the app embeds it (<c>docs/replay-3d.md</c>, "In the app's colours"): <c>embed=app</c> and the
/// theme's tokens in the address, the theme and go-to messages, the page's step in and out of the address, the page's
/// chrome read back, and the keys Avalonia's page hands to the app.
/// </summary>
public sealed class ReplayEmbedTests
{
    private static readonly Uri Page = new("http://127.0.0.1:5000/tok/app.html?src=replays%2Fa.hpr&lang=ru&step=3");

    private static readonly ReplayPlayerTheme Graphite = new(
        ReplayPlayerTheme.Css(255, 0x10, 0x11, 0x14),
        ReplayPlayerTheme.Css(255, 0x1a, 0x1c, 0x21),
        ReplayPlayerTheme.Css(0x80, 0xff, 0xff, 0xff),
        "#e8eaed",
        "#9aa0a6",
        "#3b82f6",
        "#ffffff",
        6);

    [Fact]
    public void A_colour_is_hex_with_its_alpha_only_when_not_opaque_and_the_radius_whole_pixels_up_to_16()
    {
        Assert.Equal("#101114", ReplayPlayerTheme.Css(255, 0x10, 0x11, 0x14));
        Assert.Equal("#ffffff80", ReplayPlayerTheme.Css(0x80, 0xff, 0xff, 0xff));
        Assert.Equal(0, ReplayPlayerTheme.RadiusOf(-3));
        Assert.Equal(6, ReplayPlayerTheme.RadiusOf(5.6));
        Assert.Equal(16, ReplayPlayerTheme.RadiusOf(40));
        Assert.Equal(0, ReplayPlayerTheme.RadiusOf(double.NaN));
        Assert.Equal(0, ReplayPlayerTheme.RadiusOf(double.PositiveInfinity));
    }

    [Fact]
    public void The_address_carries_embed_app_and_every_token_with_hash_as_percent_23()
    {
        var url = ReplayEmbed.Embedded(Page, Graphite with { Radius = 99 });
        var query = url.Query;
        Assert.StartsWith("?src=replays%2Fa.hpr&lang=ru&step=3&embed=app&turnlist=0&", query, StringComparison.Ordinal);
        Assert.Contains("bg=%23101114", query, StringComparison.Ordinal);
        Assert.Contains("border=%23ffffff80", query, StringComparison.Ordinal);
        Assert.Contains("accentText=%23ffffff", query, StringComparison.Ordinal);
        Assert.EndsWith("&radius=16", query, StringComparison.Ordinal);
        foreach (var token in new[] { "bg", "surface", "border", "text", "muted", "accent", "accentText", "radius" })
        {
            Assert.Contains("&" + token + "=", query, StringComparison.Ordinal);
        }

        // Embedded again (a theme change) replaces the tokens rather than adding a second set.
        var again = ReplayEmbed.Embedded(url, Graphite with { Bg = "#000000" });
        Assert.Single(again.Query.Split('&'), p => p.StartsWith("bg=", StringComparison.Ordinal));
        Assert.Single(again.Query.Split('&'), p => p.StartsWith("embed=", StringComparison.Ordinal));
        Assert.Single(again.Query.Split('&'), p => p.StartsWith("turnlist=", StringComparison.Ordinal));
        Assert.Contains("bg=%23000000", again.Query, StringComparison.Ordinal);

        // No theme read: embed=app and the hidden turn list alone, the player's own Graphite.
        Assert.Equal("?src=replays%2Fa.hpr&lang=ru&step=3&embed=app&turnlist=0", ReplayEmbed.Embedded(Page, null).Query);
    }

    [Fact]
    public void The_step_goes_in_and_out_of_the_address()
    {
        Assert.Equal(3, ReplayEmbed.StepOf(Page));
        Assert.Equal(0, ReplayEmbed.StepOf(new Uri("http://127.0.0.1:5000/tok/app.html?src=a")));
        Assert.Equal(0, ReplayEmbed.StepOf(new Uri("http://127.0.0.1:5000/tok/app.html?step=-4")));
        Assert.Equal(0, ReplayEmbed.StepOf(new Uri("http://127.0.0.1:5000/tok/app.html?step=x")));

        var at = ReplayEmbed.WithStep(Page, 41);
        Assert.Equal(41, ReplayEmbed.StepOf(at));
        Assert.Equal("?src=replays%2Fa.hpr&lang=ru&step=41", at.Query);
        Assert.Equal("?src=replays%2Fa.hpr&lang=ru", ReplayEmbed.WithStep(Page, 0).Query);
        Assert.Contains("embed=app", ReplayEmbed.WithStep(ReplayEmbed.Embedded(Page, Graphite), 7).Query, StringComparison.Ordinal);
    }

    [Fact]
    public void The_messages_are_the_players_theme_and_goto()
    {
        using var theme = JsonDocument.Parse(ReplayEmbed.ThemeMessage(Graphite with { Radius = -2 }));
        Assert.Equal("hp-replay-theme", theme.RootElement.GetProperty("type").GetString());
        var tokens = theme.RootElement.GetProperty("tokens");
        Assert.Equal("#101114", tokens.GetProperty("bg").GetString());
        Assert.Equal("#ffffff80", tokens.GetProperty("border").GetString());
        Assert.Equal("#ffffff", tokens.GetProperty("accentText").GetString());
        Assert.Equal(JsonValueKind.Number, tokens.GetProperty("radius").ValueKind);
        Assert.Equal(0, tokens.GetProperty("radius").GetInt32());
        Assert.Equal(8, tokens.EnumerateObject().Count());

        Assert.Equal("""{"type":"hp-replay-goto","step":12}""", ReplayEmbed.GoToMessage(12));
        Assert.Equal("""{"type":"hp-replay-goto","step":0}""", ReplayEmbed.GoToMessage(-5));

        // Avalonia hands it to the player's own entry; a player without one is left alone.
        var script = ReplayEmbed.MessageScript(ReplayEmbed.GoToMessage(4));
        Assert.Contains("window.hpReplay", script, StringComparison.Ordinal);
        Assert.Contains("typeof p.message === 'function'", script, StringComparison.Ordinal);
        Assert.Contains("p.message({\"type\":\"hp-replay-goto\",\"step\":4})", script, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"205,1180\"", 205.0, 1180.0)]
    [InlineData("64,1366", 64.0, 1366.0)]
    [InlineData("0,900", 0.0, 900.0)]
    public void The_page_chrome_is_read_back(string result, double chrome, double width) =>
        Assert.Equal(new PageChrome(chrome, width), ReplayEmbed.ChromeOf(result));

    [Fact]
    public void A_read_counts_only_from_a_page_at_the_views_size()
    {
        // The page still at its old size (mid-resize): its board area's width is the old one too.
        var read = ReplayEmbed.ChromeOf("\"87,664,664,460\"");
        Assert.Equal(new PageChrome(87, 664, 664, 460), read);
        Assert.True(read!.Value.Fits(664, 460.5));
        Assert.False(read.Value.Fits(1064, 686));
        Assert.Equal(0, read.Value.Sides(664));

        // Side margins come from the page's own width; a read without it is taken against the view's.
        Assert.Equal(40, new PageChrome(87, 1024, 1064, 663).Sides(1064));
        Assert.True(new PageChrome(87, 1024).Fits(1064, 663));
        Assert.Equal(40, new PageChrome(87, 1024).Sides(1064));
        Assert.Equal(0, new PageChrome(87, 1100).Sides(1064));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("\"\"")]
    [InlineData("205")]
    [InlineData("-1,900")]
    [InlineData("481,900")]
    [InlineData("64,0")]
    [InlineData("a,b")]
    [InlineData("1,2,3")]
    [InlineData("64,900,900,-1")]
    [InlineData("64,900,NaN,500")]
    [InlineData("64,900,900,500,1")]
    public void A_chrome_out_of_reason_is_not_read(string? result) => Assert.Null(ReplayEmbed.ChromeOf(result));

    [Fact]
    public void The_board_takes_the_width_at_16_by_9_plus_the_pages_bar()
    {
        Assert.Equal(Math.Round(1280 * 9 / 16.0 + 64), ReplayEmbed.InlineHeight(1280, 64));
        Assert.Equal(Math.Round(1180 * 9 / 16.0 + 64), ReplayEmbed.InlineHeight(1280, 64, sides: 100));
        // Margins past a quarter of the width are not believed; the chrome is held to reason.
        Assert.Equal(Math.Round(960 * 9 / 16.0), ReplayEmbed.InlineHeight(1280, -5, sides: 2000));
        Assert.Equal(Math.Round(1280 * 9 / 16.0 + 480), ReplayEmbed.InlineHeight(1280, 9000));
        Assert.Equal(0, ReplayEmbed.InlineHeight(0, 0));
    }

    [Theory]
    [InlineData("""{"type":"hp-host-key","key":"Escape"}""", "Escape")]
    [InlineData("""{"type":"hp-host-key","key":"AltLeft"}""", "AltLeft")]
    [InlineData("""{"type":"hp-host-key","key":"CtrlTab"}""", "CtrlTab")]
    [InlineData("\"{\\\"type\\\":\\\"hp-host-key\\\",\\\"key\\\":\\\"CtrlShiftTab\\\"}\"", "CtrlShiftTab")]
    [InlineData("""{"type":"hp-host-key","key":"ArrowRight"}""", null)]
    [InlineData("""{"type":"hp-replay-step","step":1,"turn":1}""", null)]
    [InlineData("""{"type":"hp-host-key"}""", null)]
    [InlineData("nonsense", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Only_the_apps_keys_come_back_from_the_page(string? json, string? key) => Assert.Equal(key, ReplayEmbed.HostKeyOf(json));
}
