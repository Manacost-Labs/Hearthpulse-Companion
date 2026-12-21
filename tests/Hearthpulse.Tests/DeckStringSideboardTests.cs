using Hearthpulse.Core.Cards;

namespace Hearthpulse.Tests;

/// <summary>
/// Real public deck codes with sideboards, from the HSGuru lists of the app's API cache (2026-12-21); the expected
/// values come from a decoder written apart from the app. Each reads whole, cut short and with a byte after it.
/// </summary>
public sealed class DeckStringSideboardTests
{
    public static TheoryData<string, string, int, int, string> Codes => new()
    {
        // Standard Paladin: one card in the sideboard of dbf 126621.
        {
            "AAECAZ8FCqHUBPeBB/WYB8avB7iyB53dB9roB4XrB6n4B4GKCArunwTJoASd1ATTngbP/gabqQeY3Qfx8AekgQinkggAAQHtrAed3QcAAA==",
            "Standard", 671, 30, "120429x1"
        },
        // Standard Hunter: three cards in the sideboard of dbf 125998.
        {
            "AAECAR8Mzp4GpfwGr5IHmacHmqcHm6cH9KoHmLAH9b8H978HrtgHw4sICamfBPO/B4PAB7TAB7XAB/nDB6zYB9faB9PbBwABA7H9Bq7YB4OEB67YB6aSB67YBwAA",
            "Standard", 31, 30, "114353x1,115203x1,117030x1"
        },
        // Wild Druid: E.T.C.'s band (owner 90749) and Zilliax's modules (owner 102983).
        {
            "AAEBAZICFKDNAo/2AvX8Aui6A4mLBOWwBK7ABLjZBJfvBP3EBZ/zBdv6BcekBq7ABvPKBqrqBtuXB/WYB6qvB5mxBwrpAYoOiuADr4AEuLYEhO8El6AGmqAGiaEG2cQHAAEG/esC/cQFvpkG/cQF9bMGx6QG97MGx6QG7t4Gx6QG6e0G/cQFAAA=",
            "Wild", 274, 40, "46589x1,101566x1,104949x1,104951x1,110446x1,112361x1"
        },
        // Wild Warrior: E.T.C.'s band alone.
        {
            "AAEBAQcowxbP5wL8owO4uQOPzgOT0AP5jATlsASMtwTvzgS42QS67QSX7wTipAX9xAWt7QWl9gXYgQaLlAb3lwafngbRngaRqAavqAbsqQbQsAbVugbCvga6wQb6yQbzygan0waq6gap9QbDgwfujwfqpwf8rweU2QeP9wcAAAEDpY0E/cQF784E/cQFnsIH/cQFAAA=",
            "Wild", 7, 40, "67237x1,75631x1,123166x1"
        },
    };

    [Theory]
    [MemberData(nameof(Codes))]
    public void A_code_with_a_sideboard_reads_its_format_hero_cards_and_sideboard(string code, string format, int hero, int cards, string sideboard)
    {
        var deck = DeckString.TryDecode(" " + code + "\n", "Deck", 42);

        Assert.NotNull(deck);
        Assert.Equal(code, deck.Code);
        Assert.Equal(("Deck", 42L), (deck.Name, deck.DeckId));
        Assert.Equal(format, deck.Format);
        Assert.Equal([hero], deck.HeroDbfIds);
        Assert.Equal(cards, deck.CardCount);
        Assert.Equal(sideboard, Key(deck.Sideboard));
        Assert.False(deck.SideboardUnread);
    }

    /// <summary>The deckstrings package refuses a code of no hero; the stats pool and older files hold such codes.</summary>
    [Theory]
    [MemberData(nameof(Codes))]
    public void A_code_that_names_no_hero_reads_the_same_deck_without_one(string code, string format, int hero, int cards, string sideboard)
    {
        var bytes = Convert.FromBase64String(code);
        var heroBytes = hero < 128 ? 1 : 2;
        var bare = Convert.ToBase64String([.. bytes[..3], 0, .. bytes[(4 + heroBytes)..]]);

        var deck = DeckString.TryDecode(bare);

        Assert.NotNull(deck);
        Assert.Equal(bare, deck.Code);
        Assert.Empty(deck.HeroDbfIds);
        Assert.Equal((format, cards, sideboard), (deck.Format, deck.CardCount, Key(deck.Sideboard)));
        Assert.False(deck.SideboardUnread);
    }

    [Theory]
    [MemberData(nameof(Codes))]
    public void A_cut_sideboard_keeps_the_deck_and_says_so_and_a_byte_after_the_code_is_ignored(string code, string format, int hero, int cards, string sideboard)
    {
        var bytes = Convert.FromBase64String(code);

        // Every code ends with the sideboard's empty two-copy and n-copy groups: without them its sideboard does not read.
        var cut = DeckString.TryDecode(Convert.ToBase64String(bytes[..^2]));
        Assert.NotNull(cut);
        Assert.Equal((format, hero, cards), (cut.Format, cut.HeroDbfIds.Single(), cut.CardCount));
        Assert.True(cut.SideboardUnread);

        var trailing = DeckString.TryDecode(Convert.ToBase64String([.. bytes, 0]));
        Assert.NotNull(trailing);
        Assert.Equal((format, hero, cards), (trailing.Format, trailing.HeroDbfIds.Single(), trailing.CardCount));
        Assert.Equal(sideboard, Key(trailing.Sideboard));
        Assert.False(trailing.SideboardUnread);
    }

    /// <summary>The cards in the order the game writes them: one copy, two copies, then the rest, each by dbf id.</summary>
    [Fact]
    public void Cards_keep_the_order_of_the_code()
    {
        // 0, version 1, Wild, hero 7; x1: 4, 9; x2: 1, 8; xN: (2, 4 copies), (6, 3 copies); no sideboards.
        var deck = DeckString.TryDecode(Convert.ToBase64String(new byte[] { 0, 1, 1, 1, 7, 2, 4, 9, 2, 1, 8, 2, 2, 4, 6, 3, 0 }));

        Assert.NotNull(deck);
        Assert.Equal([4, 9, 1, 8, 2, 6], deck.Cards.Keys);
        Assert.Equal([1, 1, 2, 2, 4, 3], deck.Cards.Values);
    }

    private static string Key(IReadOnlyDictionary<int, int> cards) =>
        string.Join(',', cards.OrderBy(c => c.Key).Select(c => $"{c.Key}x{c.Value}"));
}
