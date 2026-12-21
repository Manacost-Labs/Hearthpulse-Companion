using System.Text;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Collection;

namespace Hearthpulse.Tests;

/// <summary>The card browser's cards: copies joined over printings, the filters, the search and the sum.</summary>
public sealed class CollectionCardsTests
{
    private const string CardJson = """
        [
        {"id":"LEG_FB","dbfId":10,"name":"Fireball","cardClass":"MAGE","rarity":"COMMON","set":"LEGACY","type":"SPELL","cost":4,"collectible":true},
        {"id":"CORE_FB","dbfId":11,"name":"Fireball","cardClass":"MAGE","rarity":"COMMON","set":"CORE","type":"SPELL","cost":4,"collectible":true,"countAsCopyOfDbfId":10},
        {"id":"HID_FB","dbfId":12,"name":"Fireball","cardClass":"MAGE","rarity":"COMMON","set":"CORE_HIDDEN","type":"SPELL","cost":4,"collectible":true,"countAsCopyOfDbfId":10},
        {"id":"CA_DK","dbfId":20,"name":"Ёлочный рыцарь","cardClass":"DEATHKNIGHT","rarity":"LEGENDARY","set":"CATACLYSM","type":"MINION","cost":8,"collectible":true},
        {"id":"CA_DUAL","dbfId":21,"name":"Двойной удар","classes":["HUNTER","MAGE"],"rarity":"RARE","set":"CATACLYSM","type":"SPELL","cost":2,"collectible":true},
        {"id":"CA_GANG","dbfId":22,"name":"Gang Member","cardClass":"NEUTRAL","classes":["HUNTER","PALADIN","WARRIOR"],"rarity":"EPIC","set":"CATACLYSM","type":"MINION","cost":3,"collectible":true},
        {"id":"TI_N","dbfId":30,"name":"Titan's Friend","cardClass":"NEUTRAL","rarity":"COMMON","set":"TITANS","type":"MINION","cost":1,"collectible":true,"howToEarn":"Unlocked."},
        {"id":"VA_N","dbfId":40,"name":"Classic Wisp","cardClass":"NEUTRAL","rarity":"COMMON","set":"VANILLA","type":"MINION","cost":0,"collectible":true},
        {"id":"EV_N","dbfId":50,"name":"Event Gift","cardClass":"NEUTRAL","rarity":"RARE","set":"EVENT","type":"MINION","cost":7,"collectible":true},
        {"id":"SKIN","dbfId":60,"name":"Skin","cardClass":"MAGE","set":"HERO_SKINS","type":"HERO","collectible":true},
        {"id":"TOKEN","dbfId":70,"name":"Token","cardClass":"MAGE","rarity":"COMMON","set":"CATACLYSM","type":"MINION","cost":1}
        ]
        """;

    private static readonly HashSet<string> Standard = new(StringComparer.Ordinal) { "CORE", "EVENT", "CATACLYSM" };

    private static readonly CardDb Cards = CardDb.Parse("ruRU", new MemoryStream(Encoding.UTF8.GetBytes(CardJson)));

    private static readonly CardCollection Owned = new(new Dictionary<string, OwnedCopies>(StringComparer.Ordinal)
    {
        ["LEG_FB"] = new(1, 0, 0),
        ["CA_DUAL"] = new(2, 0, 0),
        ["CA_GANG"] = new(0, 1, 0),
    }, 0, new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc));

    private static CollectionCards Build(params IReadOnlyDictionary<string, string>[] names) => CollectionCards.Build(Owned, Cards, names, Standard);

    private static string[] Ids(IEnumerable<CollectionCard> cards) => [.. cards.Select(c => c.Card.Id)];

    [Fact]
    public void Every_collectible_card_but_skins_and_hidden_printings_is_listed_by_class_cost_and_name()
    {
        var cards = Build();

        Assert.Equal(["CA_DK", "CA_DUAL", "CA_GANG", "CORE_FB", "LEG_FB", "VA_N", "TI_N", "EV_N"], Ids(cards.All));
    }

    [Fact]
    public void A_printing_counts_the_copies_of_the_printings_it_is_joined_to()
    {
        var cards = Build().All.ToDictionary(c => c.Card.Id, StringComparer.Ordinal);

        Assert.Equal(1, cards["CORE_FB"].Owned);
        Assert.Equal(1, cards["LEG_FB"].Owned);
        Assert.Equal(cards["LEG_FB"].Printing, cards["CORE_FB"].Printing);
        // The Core printing cannot be crafted: the Legacy one can.
        Assert.Equal(40, cards["CORE_FB"].DustEach);
        Assert.Equal(1, cards["CA_GANG"].Have);
        Assert.Equal(1, cards["CA_DK"].Limit);
        Assert.Equal(0, cards["CA_DK"].Have);
        Assert.Null(cards["VA_N"].DustEach);
        Assert.True(cards["TI_N"].CraftUncertain);
    }

    [Fact]
    public void A_multi_class_card_is_found_under_each_of_its_classes_and_not_as_neutral()
    {
        var cards = Build();

        Assert.Equal(["CA_DUAL", "CORE_FB", "LEG_FB"], Ids(cards.Find(new() { Class = "MAGE" })));
        Assert.Equal(["CA_DUAL", "CA_GANG"], Ids(cards.Find(new() { Class = "HUNTER" })));
        Assert.Equal(["VA_N", "TI_N", "EV_N"], Ids(cards.Find(new() { Class = "NEUTRAL" })));
        Assert.Equal(["HUNTER", "MAGE"], Cards.Get("CA_DUAL")!.Classes);
    }

    [Fact]
    public void The_format_owned_set_cost_and_rarity_narrow_the_cards()
    {
        var cards = Build();

        Assert.Equal(["CA_DK", "CA_DUAL", "CA_GANG", "CORE_FB", "EV_N"], Ids(cards.Find(new() { Format = CollectionFormat.Standard })));
        Assert.Equal(["CA_DK", "CA_DUAL", "CA_GANG", "CORE_FB", "LEG_FB", "TI_N", "EV_N"], Ids(cards.Find(new() { Format = CollectionFormat.Wild })));
        Assert.Equal(8, cards.Find(new()).Count);
        Assert.Equal(["CA_DUAL", "CA_GANG", "CORE_FB", "LEG_FB"], Ids(cards.Find(new() { Ownership = CardOwnership.Owned })));
        // Missing: fewer copies than a deck holds, so one Fireball and one golden Gang Member of two are in both.
        Assert.Equal(["CA_DK", "CA_GANG", "CORE_FB", "LEG_FB", "VA_N", "TI_N", "EV_N"], Ids(cards.Find(new() { Ownership = CardOwnership.Missing })));
        Assert.Equal(["LEG_FB"], Ids(cards.Find(new() { Set = "LEGACY" })));
        Assert.Equal(["CA_DUAL"], Ids(cards.Find(new() { Cost = 2 })));
        Assert.Equal(["CA_DK", "EV_N"], Ids(cards.Find(new() { Cost = CollectionCards.CostOrMore })));
        Assert.Equal(["CA_DK"], Ids(cards.Find(new() { Rarity = "LEGENDARY" })));
        Assert.Empty(cards.Find(new() { Format = CollectionFormat.Standard, Set = "LEGACY" }));
    }

    [Theory]
    [InlineData("ёлочный", "CA_DK")]
    [InlineData("ЕЛОЧ рыц", "CA_DK")]
    [InlineData("ball  fire", "CORE_FB LEG_FB")]
    [InlineData("titans", "TI_N")]
    [InlineData("yule knight", "CA_DK")]
    [InlineData("strike", "CA_DUAL")]
    [InlineData("удар strike", "CA_DUAL")]
    [InlineData("knight рыцарь wisp", "")]
    [InlineData(" , ", "CA_DK CA_DUAL CA_GANG CORE_FB LEG_FB VA_N TI_N EV_N")]
    public void The_search_finds_every_word_in_a_name_of_any_language(string search, string expected)
    {
        var english = new Dictionary<string, string>(StringComparer.Ordinal) { ["CA_DK"] = "Yule Knight", ["CA_DUAL"] = "Double Strike", ["LEG_FB"] = "Fireball" };

        var found = Build(english).Find(new() { Search = search });

        Assert.Equal(expected, string.Join(' ', Ids(found)));
    }

    [Fact]
    public void Names_that_arrive_later_are_searched_too()
    {
        var cards = Build();
        Assert.Empty(cards.Find(new() { Search = "yule" }));

        var named = cards.WithNames([new Dictionary<string, string>(StringComparer.Ordinal) { ["CA_DK"] = "Yule Knight" }]);

        Assert.Equal(["CA_DK"], Ids(named.Find(new() { Search = "yule" })));
        Assert.Same(cards.All, named.All);
    }

    [Fact]
    public void The_sum_crafts_each_missing_copy_once_and_counts_what_dust_cannot_buy()
    {
        var sum = CollectionCards.Sum(Build().All);

        Assert.Equal(8, sum.Cards);
        Assert.Equal(4, sum.CardsOwned);
        // The legendary 1600, the gang epic's second copy 400, Fireball's second copy 40 once for both printings, Titans 2 x 40.
        Assert.Equal(2120, sum.DustToComplete);
        Assert.True(sum.DustEstimated);
        // Classic and event cards: two copies each.
        Assert.Equal(4, sum.UncraftableMissing);
    }

    [Fact]
    public void An_empty_selection_sums_to_nothing()
    {
        Assert.Equal(new CollectionCardSum(0, 0, 0, false, 0), CollectionCards.Sum([]));
        Assert.Empty(CollectionCards.Empty.Find(new()));
    }

    [Theory]
    [InlineData("  Ragnaros, the  Firelord ", "ragnaros the firelord")]
    [InlineData("Ван-Клиф", "ванклиф")]
    [InlineData("C'Thun", "cthun")]
    [InlineData("Ёж", "еж")]
    [InlineData(null, "")]
    public void A_search_key_keeps_lower_case_letters_and_digits(string? text, string key) =>
        Assert.Equal(key, CollectionCards.SearchKey(text));
}
