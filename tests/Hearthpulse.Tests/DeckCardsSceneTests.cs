using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Stats;

namespace Hearthpulse.Tests;

/// <summary>The made-up games of the render check's card tables: every state the tables show is in them.</summary>
public sealed class DeckCardsSceneTests
{
    /// <summary>Seven costs with four cards each (a third of them neutral, none legendary), and the Mage hero a deck code needs.</summary>
    internal static CardDb SceneCards()
    {
        var cards = Enumerable.Range(0, 28).Select(i => new
        {
            id = $"SCENE_{i}",
            dbfId = 1000 + i,
            name = $"Card {i}",
            cost = 1 + (i % 7),
            type = i % 2 == 0 ? "MINION" : "SPELL",
            rarity = "COMMON",
            cardClass = i % 3 == 0 ? "NEUTRAL" : "MAGE",
            collectible = true,
        }).Cast<object>().Append(new { id = "HERO_08", dbfId = 637, name = "Jaina", type = "HERO", cardClass = "MAGE" });
        return CardDb.Parse("enUS", new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(cards))));
    }

    [Fact]
    public void The_scene_is_one_deck_of_eighty_games_that_all_saved_their_cards()
    {
        var cards = SceneCards();
        var family = DeckCardsScene.Build(cards);

        Assert.NotNull(family);
        Assert.Equal(DeckCardsScene.Games, family.Games.Count);
        Assert.Equal(DeckCardsScene.Games, DeckDetails.CardDataGames(family.Games));
        Assert.Equal(30, family.Main.Cards.Values.Sum());
    }

    [Fact]
    public void The_scene_has_cards_above_and_below_the_deck_and_two_drawn_too_rarely_to_judge()
    {
        var cards = SceneCards();
        var family = DeckCardsScene.Build(cards)!;
        var baseline = DeckDetails.CardBaseline(family.Games);
        var stats = DeckDetails.Cards(family, family.Games, cards);

        var judged = stats.Where(c => c.WhenDrawn.Games >= DeckDetails.SmallSample).ToList();
        var verdicts = judged.Select(c => DeckDetails.Verdict(DeckDetails.Points(c.WhenDrawn.WinRate, baseline))).ToList();

        Assert.Equal(17, stats.Count);
        Assert.Equal(2, stats.Count - judged.Count);
        Assert.True(verdicts.Count(v => v > 0) >= 3, "cards the table marks as winning");
        Assert.True(verdicts.Count(v => v < 0) >= 3, "cards the table marks as losing");
        Assert.True(verdicts.Count(v => v == 0) >= 5, "cards in between");
        Assert.All(judged, c => Assert.True(c.WhenPlayed.Games > 0 || c.WhenDrawn.Games < 10, "a card drawn often is played"));
    }

    [Fact]
    public void The_scene_gives_the_same_games_every_time()
    {
        var cards = SceneCards();
        var first = DeckCardsScene.Build(cards)!;
        var second = DeckCardsScene.Build(cards)!;

        Assert.Equal(first.Games.Select(g => (g.Key, g.Result, g.Mulligan, g.CardsDrawn, g.CardsPlayed)), second.Games.Select(g => (g.Key, g.Result, g.Mulligan, g.CardsDrawn, g.CardsPlayed)));
    }

    [Fact]
    public void A_few_games_or_games_without_card_data_are_the_same_games_cut_short_or_bare()
    {
        var cards = SceneCards();
        var all = DeckCardsScene.Build(cards)!;
        var few = DeckCardsScene.Build(cards, 4)!;
        var bare = DeckCardsScene.Build(cards, 12, cardData: false)!;

        Assert.Equal(all.Games.OrderBy(g => g.StartedAt).Take(4).Select(g => g.Key), few.Games.OrderBy(g => g.StartedAt).Select(g => g.Key));
        Assert.Equal(4, DeckDetails.CardDataGames(few.Games));
        Assert.Equal(12, bare.Games.Count);
        Assert.Equal(0, DeckDetails.CardDataGames(bare.Games));
    }

    [Fact]
    public void Without_the_cards_for_the_deck_there_is_no_scene() => Assert.Null(DeckCardsScene.Build(CardDb.Empty));
}
