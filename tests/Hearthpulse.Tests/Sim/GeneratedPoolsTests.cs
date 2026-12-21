using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using Hearthpulse.Core.Battlegrounds.Effects.Secrets;
using Hearthpulse.Core.Battlegrounds.Effects.Timewarped;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// The generated minion pools against the card data of the patch they name (Fixtures/BgPools: cards of HearthstoneJSON
/// 260747, patch 37.2.2). Battlegrounds stats change server-side without a client build: the pools were once left at
/// 37.0.0.255130 stats (Eudora 8/3, The Last One Standing 15/15) and without Rot Hide Gnoll. HearthstoneJSON gives the
/// season's Resilient minions no RESILIENT mechanic (258741: none, 260747: KEYWORD_RESILIENT), so the generators read it
/// from the text (bgdata.printed_resilient).
/// </summary>
public sealed class GeneratedPoolsTests
{
    private static readonly Lazy<CardDb> Cards = new(() =>
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "BgPools", "cards-260747.json"));
        return CardDb.Parse("enUS", stream);
    });

    private static readonly Dictionary<string, Tribe> Tribes = new(StringComparer.Ordinal)
    {
        ["BEAST"] = Tribe.Beast, ["DEMON"] = Tribe.Demon, ["DRAGON"] = Tribe.Dragon, ["ELEMENTAL"] = Tribe.Elemental,
        ["MECHANICAL"] = Tribe.Mech, ["MURLOC"] = Tribe.Murloc, ["NAGA"] = Tribe.Naga, ["PIRATE"] = Tribe.Pirate,
        ["QUILBOAR"] = Tribe.Quilboar, ["UNDEAD"] = Tribe.Undead, ["ABERRATION"] = Tribe.Aberration, ["ALL"] = Tribe.All,
    };

    [Fact]
    public void Every_pool_names_the_patch_of_the_relevance_table()
    {
        Assert.Equal("37.2.2.260747", CombatRelevance.Patch);
        Assert.Equal(GhastcoilerPool.Patch, CombatRelevance.Patch);
        Assert.Equal(UndeadPool.Patch, CombatRelevance.Patch);
        Assert.Equal(PiratePool.Patch, CombatRelevance.Patch);
        Assert.Equal(BattlecryPool.Patch, CombatRelevance.Patch);
        Assert.Equal(MinionPool.Patch, CombatRelevance.Patch);
        Assert.Equal(UndeadCreationPool.Patch, CombatRelevance.Patch);
    }

    [Fact]
    public void Undead_creations_combine_two_printed_parts_up_to_the_tavern_tier()
    {
        var all = UndeadCreationPool.ForTier(6);
        Assert.Equal(25, all.Select(c => c.CardId).Distinct().Count());
        Assert.Equal(18, all.Select(c => c.CreationPart).Distinct().Count());
        Assert.Equal(25 * 18, all.Count);
        Assert.Equal(all.Count, all.DistinctBy(c => (c.CardId, c.CreationPart)).Count());
        Assert.Equal(all, UndeadCreationPool.ForTier(0));
        foreach (var creation in all)
        {
            var first = Cards.Value.Get(creation.CardId);
            var second = Cards.Value.Get(creation.CreationPart);
            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.DoesNotContain("DEATHRATTLE", second.Mechanics);
            Assert.False(creation.Golden);
            Assert.Equal((first.Attack + second.Attack, first.Health + second.Health, Math.Max(first.TechLevel, second.TechLevel)),
                (creation.Attack, creation.Health, creation.TechLevel));
            Assert.Equal(first.Races.Concat(second.Races).Aggregate(Tribe.None, (result, race) => result | Tribes[race]), creation.Tribes);
            var tags = first.Mechanics.Concat(second.Mechanics);
            Assert.Equal(Traits.KeywordsFromMechanics(tags), creation.Keywords);
            Assert.Equal(Traits.MechanicsFrom(tags), creation.Mechanics);
        }

        for (var tier = 1; tier <= 6; tier++)
        {
            Assert.Equal(all.Where(c => c.TechLevel <= tier), UndeadCreationPool.ForTier(tier));
        }
    }

    [Theory]
    [InlineData(98735, "Swap the Attack and Health of a minion.")]
    [InlineData(99578, "Give a friendly minion +1/+1.")]
    [InlineData(113913, "Summon a 1/1 Skeleton.")]
    [InlineData(134593, "Get an Unholy Ritual.")]
    [InlineData(99201, "Summon two 1/1 Skeletons.")]
    [InlineData(99161, "Give adjacent minions +2 Health.")]
    [InlineData(95253, "Give an Undead +2/+7.")]
    public void The_seven_secondary_battlecries_match_the_printed_cards(int dbfId, string text)
    {
        var card = Cards.Value.Get(dbfId);
        Assert.NotNull(card);
        Assert.Contains("BATTLECRY", card.Mechanics);
        Assert.EndsWith(text, card.Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("BG19_010")]
    [InlineData("BG25_008")]
    [InlineData("BG36_202")]
    [InlineData("BG_TTN_401")]
    [InlineData("BG26_537")]
    [InlineData("BG37_Giant_822")]
    [InlineData("BG37_515")]
    [InlineData("BG30_MagicItem_442t")]
    public void Summons_keep_their_own_tier_even_when_summoned_by_a_different_card(string id)
    {
        var card = Cards.Value.Get(id);
        Assert.NotNull(card);
        var normal = Tokens.Make(id, card.Attack, card.Health, Tribe.None);
        var golden = Tokens.Make(id, card.Attack, card.Health, Tribe.None, golden: true);
        Assert.Equal(card.TechLevel, normal.TechLevel);
        Assert.Equal(card.TechLevel, golden.TechLevel);
        Assert.Equal(card.TechLevel, normal.RebornCopy().TechLevel);
    }

    [Theory]
    [InlineData("BG27_016")] // Champion of Sargeras: 12/12 (8/8 in 37.0.0.255130)
    [InlineData("BG28_300")] // Harmless Bonehead
    [InlineData("BG25_022")] // Scarlet Skull
    [InlineData("BG26_800")] // Manasaber: back in the pool at 37.2
    [InlineData("BG37_051")] // Underrot Infestor: new at 37.2
    [InlineData("BG34_690")] // Plaguerunner: 6/3 at 37.2.2 (4/2)
    [InlineData("BGS_018")] // Goldrinn: 6/6 at 37.2.2 (5/5)
    [InlineData("BG35_881")] // Leyline Surfacer: back in the pool at 37.2.2
    public void Ghastcoiler_pool_prints_the_card_data(string cardId) =>
        AssertPrinted(GhastcoilerPool.Minions, cardId);

    [Theory]
    [InlineData("BG34_320")] // The Last One Standing: 8/8 at 37.2.2 (10/10; 15/15 in 37.0.0.255130)
    [InlineData("BG34_690")] // Plaguerunner
    [InlineData("BG25_013")] // Rot Hide Gnoll
    [InlineData("BG28_300")] // Harmless Bonehead
    [InlineData("BG25_022")] // Scarlet Skull
    [InlineData("BG37_042")] // Crypt Crawler: new at 37.2
    [InlineData("BG30_124")] // Thundering Abomination: back in the pool at 37.2
    public void Undead_pool_prints_the_card_data(string cardId) =>
        AssertPrinted(UndeadPool.Minions, cardId);

    [Theory]
    [InlineData("BG37_238")] // Cut-rate Crewman: new at 37.2, Taunt
    [InlineData("BG34_320")] // The Last One Standing: all types
    public void Pirate_pool_prints_the_card_data(string cardId) =>
        AssertPrinted(PiratePool.Minions, cardId);

    [Theory]
    [InlineData("BG37_005")] // Hardy Felhound: "Resilient"
    [InlineData("BG37_006")] // Nonchalant Napper: "Resilient / Whenever this is attacked..."
    [InlineData("BG37_008")] // Imp-erial: "Taunt, Resilient / Mission: ..."
    public void Printed_Resilient_reaches_the_pool_as_a_keyword(string cardId)
    {
        var card = Cards.Value.Get(cardId);
        Assert.NotNull(card);
        Assert.DoesNotContain("RESILIENT", card.Mechanics);
        Assert.True(Traits.PrintsResilient(cardId));
        var entry = AssertPrinted(MinionPool.Minions, cardId);
        Assert.True(entry.Resilient);
    }

    [Fact]
    public void A_pool_minion_without_a_deathrattle_or_undead_type_is_in_neither_pool()
    {
        // Hardy Felhound: a Demon with Resilient only.
        Assert.True(Cards.Value.Get("BG37_005") is { IsBattlegroundsPoolMinion: true });
        Assert.Equal(-1, GhastcoilerPool.IndexOf("BG37_005"));
        Assert.Equal(-1, UndeadPool.IndexOf("BG37_005"));
    }

    [Fact]
    public void A_minion_that_left_the_pool_is_in_no_pool()
    {
        // Sacrificial Wrathguard: a Deathrattle Demon of 37.0, out of the pool at 37.2.
        Assert.True(Cards.Value.Get("BG36_362") is { IsBattlegroundsPoolMinion: false });
        Assert.Equal(-1, GhastcoilerPool.IndexOf("BG36_362"));
        Assert.DoesNotContain(MinionPool.Minions, m => m.CardId == "BG36_362");
    }

    [Fact]
    public void A_minion_that_left_the_pool_at_37_2_2_is_in_no_pool()
    {
        // Crimson Vindicator: a Rally Dragon of 37.2, out of the pool at 37.2.2.
        Assert.True(Cards.Value.Get("BG36_241") is { IsBattlegroundsPoolMinion: false });
        Assert.DoesNotContain(MinionPool.Minions, m => m.CardId == "BG36_241");
    }

    private static SimMinion AssertPrinted(IReadOnlyList<SimMinion> pool, string cardId)
    {
        var card = Cards.Value.Get(cardId);
        Assert.NotNull(card);
        Assert.True(card.IsBattlegroundsPoolMinion, cardId);
        var entry = Assert.Single(pool, m => m.CardId == cardId);
        var tribes = card.Races.Aggregate(Tribe.None, (all, race) => all | Tribes[race]);
        var keywords = Traits.KeywordsFromMechanics(card.Mechanics) | (Traits.PrintsResilient(cardId) ? Keyword.Resilient : Keyword.None);
        Assert.Equal((card.Attack, card.Health, card.TechLevel, tribes, keywords),
            (entry.Attack, entry.Health, entry.TechLevel, entry.Tribes, entry.Keywords));
        Assert.False(entry.Golden);
        return entry;
    }
}
