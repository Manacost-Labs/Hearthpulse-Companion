using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

public sealed class UndeadCreationEffectsTests
{
    private static SimMinion Dies(string id, bool golden = false) =>
        Minion(1, 1, Keyword.Taunt, id, Tribe.Undead, golden, CardMechanic.Deathrattle);

    [Fact]
    public void The_chicken_gets_arms_dealer_and_aura_bonuses_and_the_ghoul_sees_both_deaths()
    {
        var ours = Side(Dies("BG26_RLK_833"), Minion(1, 2, cardId: "BG26_RLK_824", tribes: Tribe.Undead),
            Minion(1, 2, cardId: "BG33_115", tribes: Tribe.Undead), Minion(1, 2, cardId: "BG26_tt_004"));
        var survivors = Fight(ours, Side(Minion(1, 1)), false).Ours;
        var chicken = survivors[0];
        Assert.Equal(("BG_RLK_833t", 5, 3, 1), (chicken.CardId, chicken.Attack, chicken.Health, chicken.TechLevel));
        Assert.Equal(Tribe.Undead | Tribe.Beast, chicken.Tribes);
        Assert.Equal(3, survivors[3].Attack);
    }

    [Theory]
    [InlineData("BG26_GIL_513", false, 1, 0, true)]
    [InlineData("BG28_306", false, 1, 1, true)]
    [InlineData("BG28_306", true, 2, 2, true)]
    [InlineData("BG28_304", false, 4, 6, false)]
    [InlineData("BG28_304", true, 8, 12, false)]
    [InlineData("BG_RLK_957", false, 2, 1, false)]
    public void Only_the_eligible_survivors_are_buffed(string card, bool golden, int attack, int health, bool all)
    {
        var ours = Side(Dies(card, golden), Minion(2, 3, tribes: Tribe.Beast), Minion(3, 4, tribes: Tribe.Undead));
        var survivors = Fight(ours, Side(Minion(1, 1)), false).Ours;
        Assert.Equal(all ? (2 + attack, 3 + health) : (2, 3), (survivors[0].Attack, survivors[0].Health));
        Assert.Equal((3 + attack, 4 + health), (survivors[1].Attack, survivors[1].Health));
    }

    [Theory]
    [InlineData(false, 2, 3, 1, 2)]
    [InlineData(true, 4, 6, 2, 4)]
    public void Reborn_and_avenge_are_distinct_buff_events(bool golden, int ja, int jh, int aa, int ah)
    {
        var ours = Side(Minion(1, 1, Keyword.Reborn | Keyword.Taunt),
            Minion(2, 3, cardId: "BG25_005", golden: golden), Minion(1, 2, cardId: "BG25_014", golden: golden),
            Minion(6, 1, cardId: "BG25_003") with { FriendlyDeathsBeforeCapture = 3 });
        var survivors = Fight(ours, Side(Minion(1, 1)), false).Ours;
        Assert.Equal((2 + ja, 3 + jh), (survivors[1].Attack, survivors[1].Health));
        Assert.Equal((1 + aa, 2 + ah), (survivors[2].Attack, survivors[2].Health));
        Assert.True(survivors[3].Taunt && survivors[3].Reborn);
    }

    [Theory]
    [InlineData("BG26_LOOT_534", false, "TB_BaconShop_HP_008a", 1)]
    [InlineData("BG_LOE_012", false, "TB_BaconShop_HP_008a", 1)]
    [InlineData("BG33_111", false, "BG33_112", 1)]
    [InlineData("BG33_111", true, "BG33_112", 2)]
    [InlineData("BG26_ICC_065", false, Tokens.SkeletonId, 2)]
    public void The_right_cards_are_added_to_hand(string id, bool golden, string gift, int count)
    {
        var result = Fight(Side(Dies(id, golden)), Side(Minion(1, 1)), false);
        Assert.Equal(Enumerable.Repeat($"we get {gift}", count), result.Lines("we get "));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Campfire_shadow_keeps_only_the_enemy_minions_printed_stats(bool golden, int count)
    {
        var target = Minion(2, 3, cardId: "TARGET") with { Attack = 8, Health = 10, MaxHealth = 10, Enchantments = ["BG37_900e"] };
        var fight = new Fight(Side(Minion(10, 1, cardId: "BG33_113", golden: golden)),
            Side(target), EffectRegistry.Default, new RandomChooser(new Random(5)), trace: false);
        fight.Run(true, 0);
        Assert.Equal(count, fight.Ours.Hand.Count);
        Assert.All(fight.Ours.Hand, card =>
        {
            Assert.Equal(("TARGET", 2, 3), (card.CardId, card.Attack, card.Health));
            Assert.Empty(card.Enchantments);
        });
    }

    [Fact]
    public void Bone_drake_adds_a_dragon_within_the_tavern_tier()
    {
        var ours = Side(Dies("BG26_ICC_027")) with { TavernTier = 3 };
        var fight = new Fight(ours, Side(Minion(1, 1)), EffectRegistry.Default, new RandomChooser(new Random(5)), trace: false);
        fight.Run(false, 0);
        var dragon = Assert.Single(fight.Ours.Hand);
        Assert.NotEqual(Tribe.None, dragon.Tribes & Tribe.Dragon);
        Assert.InRange(dragon.TechLevel, 1, 3);
    }
}
