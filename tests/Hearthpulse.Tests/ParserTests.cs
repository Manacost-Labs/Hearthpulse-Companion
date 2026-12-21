using System.Globalization;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Memory;

namespace Hearthpulse.Tests;

public sealed class ParserTests
{
    [Fact]
    public void Card_names_fall_back_to_the_name_the_client_logged()
    {
        using var json = new MemoryStream("""[{"id":"BG_KNOWN","name":"Known Card"}]"""u8.ToArray());
        var cards = CardDb.Parse("enUS", json);
        Assert.Equal("Known Card", cards.NameOr("BG_KNOWN", "Logged"));
        Assert.Equal("Logged Name", cards.NameOr("BG_MISSING", "Logged Name"));
        Assert.Equal("BG_MISSING", cards.NameOr("BG_MISSING", ""));
    }

    [Fact]
    public void Deck_codes_round_trip()
    {
        // Version 1, Standard, one hero (dbf 7), cards: 1x dbf 1, 2x dbf 300, 3x dbf 70000.
        byte[] payload = [0, 1, 2, 1, 7, 1, 1, 1, 0xAC, 0x02, 1, 0xF0, 0xA2, 0x04, 3];
        var deck = DeckString.TryDecode(Convert.ToBase64String(payload), "Test", 42);
        Assert.NotNull(deck);
        Assert.Equal("Standard", deck!.Format);
        Assert.Equal([7], deck.HeroDbfIds);
        Assert.Equal(1, deck.Cards[1]);
        Assert.Equal(2, deck.Cards[300]);
        Assert.Equal(3, deck.Cards[70000]);
        Assert.Equal(6, deck.CardCount);
    }

    [Theory]
    [InlineData(1, 0, "Bronze 10")]
    [InlineData(10, 0, "Bronze 1")]
    [InlineData(41, 0, "Diamond 10")]
    [InlineData(50, 0, "Diamond 1")]
    [InlineData(51, 1204, "Legend 1,204")]
    public void Rank_display(int starLevel, int legend, string expected)
    {
        // The stored text is culture-independent; ru-RU used to save "Legend 1 204" with a no-break space.
        var rank = new RankInfo("Standard", 5, starLevel, legend, 140);
        Assert.Equal(expected, rank.Text);
    }

    [Fact]
    public void Rank_is_grouped_for_the_culture_only_when_shown()
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ru-RU");
            var rank = new RankInfo("Standard", 5, 51, 1204, 140);
            Assert.Equal("Legend 1,204", rank.Text);
            var group = CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator;
            Assert.Equal($"Legend 1{group}204", rank.Display);
            Assert.Equal($"Legend 1{group}204", RankInfo.Localize("Legend 1,204"));
            Assert.Equal("Legend 1.204", RankInfo.Localize("Legend 1,204", new CultureInfo("de-DE")));
            Assert.Equal("Gold 4", RankInfo.Localize("Gold 4"));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [Theory]
    [InlineData("Legend 1 204", "Legend 1,204")] // ru-RU, no-break space
    [InlineData("Legend 1 204", "Legend 1,204")] // fr-FR, narrow no-break space
    [InlineData("Legend 1.204", "Legend 1,204")] // de-DE
    [InlineData("Legend 1,204", "Legend 1,204")]
    [InlineData("Legend 87", "Legend 87")]
    [InlineData("Legend", "Legend")]
    [InlineData("Diamond 4", "Diamond 4")]
    [InlineData(null, null)]
    public void Saved_rank_text_is_normalized(string? saved, string? expected) =>
        Assert.Equal(expected, RankInfo.Normalize(saved));
}
