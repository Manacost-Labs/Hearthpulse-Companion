using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Deaths;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

public sealed class CreationBattlecryTests
{
    private static SimMinion Pair(int second, string first = "BG26_RLK_824", int tier = 3) =>
        UndeadCreationPool.ForTier(tier).Single(m => m.CardId == first && m.CreationPart == second);

    private static Fight Start(SimSide ours, SimSide? theirs = null, int pick = 0) =>
        new(ours, theirs ?? Side(), EffectRegistry.Default, new RandomChooser(new ScriptedRandom(pick)), trace: true);

    [Theory]
    [InlineData(99201, false, 2)] // Grim Necromancer
    [InlineData(99201, true, 4)]
    [InlineData(113913, false, 1)] // Museum Mummy
    public void Rylak_triggers_the_second_part_and_Arms_Dealer_buffs_its_skeletons(int part, bool golden, int count)
    {
        var creation = Pair(part);
        var rylak = Minion(1, 1, Keyword.Taunt, "BG37_Giant_300", golden: golden);
        var fight = Start(Side(creation, rylak));
        fight.Destroy(fight.Ours.Minions[1]);
        fight.ResolveDeaths();

        var skeletons = fight.Ours.Minions.Skip(1).ToArray();
        Assert.Equal(count, skeletons.Length);
        Assert.All(skeletons, m => Assert.Equal((Tokens.SkeletonId, 2, 1), (m.Spec.CardId, m.Attack, m.Health)));
        Assert.Equal(golden ? 2 : 1, fight.Ours.Counter(Core.Battlegrounds.Fight.BattlecriesTriggeredKey));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void Patrolling_Gargoyle_gets_Unholy_Rituals_without_casting_them(bool golden, int count)
    {
        var cutlassier = Minion(2, 2, cardId: "BG37_516") with { ScriptData1 = 3 };
        var fight = Start(Side(Pair(134593) with { Golden = golden }, cutlassier));
        fight.TriggerBattlecry(fight.Ours.Minions[0]);
        Assert.Equal(count, fight.Log.Count(line => line == "we get BG37_900"));
        Assert.Equal(3 - count, fight.Ours.Minions[1].Counter);
        Assert.Empty(fight.Ours.Hand);
        Assert.Empty(fight.Ours.Minions[0].Spec.Enchantments);
    }

    [Fact]
    public void Sunborne_Valkyr_buffs_only_the_two_living_neighbours()
    {
        var fight = Start(Side(Minion(2, 2), Minion(3, 3), Pair(99161), Minion(4, 4)));
        fight.TriggerBattlecry(fight.Ours.Minions[2]);
        Assert.Equal([2, 5, Pair(99161).Health, 6], fight.Ours.Minions.Select(m => m.Health));
    }

    [Fact]
    public void Fallen_Sun_Cleric_chooses_another_friendly_minion()
    {
        var fight = Start(Side(Pair(99578), Minion(2, 2), Minion(5, 6)), Side(Minion(10, 10)), pick: 1);
        fight.TriggerBattlecry(fight.Ours.Minions[0]);
        Assert.Equal([Pair(99578).Health, 2, 7], fight.Ours.Minions.Select(m => m.Health));
        Assert.Equal(6, fight.Ours.Minions[2].Attack);
        Assert.Equal(10, Assert.Single(fight.Theirs.Minions).Health);
    }

    [Fact]
    public void Possessive_Banshee_gives_two_seven_only_to_another_Undead()
    {
        var fight = Start(Side(Pair(95253, tier: 4), Minion(1, 3, tribes: Tribe.Beast), Minion(3, 3, tribes: Tribe.Undead)));
        fight.TriggerBattlecry(fight.Ours.Minions[0]);
        Assert.Equal((5, 10), (fight.Ours.Minions[2].Attack, fight.Ours.Minions[2].Health));
        Assert.Equal(3, fight.Ours.Minions[1].Health);
    }

    [Fact]
    public void Crazed_Alchemist_swaps_the_chosen_minions_current_stats()
    {
        var fight = Start(Side(Pair(98735), Minion(2, 6) with { MaxHealth = 8 }));
        fight.TriggerBattlecry(fight.Ours.Minions[0]);
        var target = fight.Ours.Minions[1];
        Assert.Equal((6, 2, 2), (target.Attack, target.Health, target.MaxHealth));
    }

    [Theory]
    [InlineData(98735, 7, 3)]
    [InlineData(95253, 5, 14)]
    [InlineData(99578, 3, 7)]
    public void Only_unrestricted_targeting_can_pick_the_opposing_Undead(int part, int attack, int health)
    {
        var source = Pair(part, tier: 4);
        var fight = Start(Side(source), Side(Minion(3, 7, tribes: Tribe.Undead)));
        fight.TriggerBattlecry(fight.Ours.Minions[0]);
        var target = Assert.Single(fight.Theirs.Minions);
        Assert.Equal((attack, health), (target.Attack, target.Health));
        Assert.Equal((source.Attack, source.Health), (fight.Ours.Minions[0].Attack, fight.Ours.Minions[0].Health));
    }

    [Fact]
    public void A_full_board_still_counts_the_cry_and_summons_only_what_fits()
    {
        var fight = Start(Side([Pair(99201), .. Enumerable.Repeat(Minion(0, 1), 5)]));
        fight.TriggerBattlecry(fight.Ours.Minions[0], times: 2);
        Assert.Equal(7, fight.Ours.Count);
        Assert.Equal(Tokens.SkeletonId, fight.Ours.Minions[1].Spec.CardId);
        Assert.Equal(2, fight.Ours.Counter(Core.Battlegrounds.Fight.BattlecriesTriggeredKey));
    }

    [Fact]
    public void A_copied_creation_still_has_the_primary_deathrattle_and_the_secondary_battlecry()
    {
        var lostSpirit = Pair(99201, "BG26_GIL_513").RebornCopy().PlainCopy();
        var fight = Start(Side(lostSpirit));
        var creation = fight.Ours.Minions[0];
        fight.TriggerBattlecry(creation);
        fight.Destroy(creation);
        fight.ResolveDeaths();
        Assert.Equal(2, fight.Ours.Count);
        Assert.All(fight.Ours.Minions, m => Assert.Equal((Tokens.SkeletonId, 2, 1), (m.Spec.CardId, m.Attack, m.Health)));
    }

    [Fact]
    public void Only_an_active_trigger_makes_an_unknown_second_battlecry_an_unimplemented_effect()
    {
        var unknown = Pair(99201) with { CreationPart = int.MaxValue };
        Assert.Empty(CombatSimulator.Explain(Side(unknown), false));
        foreach (var side in new[]
        {
            Side(unknown, Minion(1, 1, cardId: "BG37_Giant_300")),
            Side(unknown, Minion(1, 1, cardId: "BG31_999") with { Remembered = [Minion(1, 1, cardId: "BG37_Giant_300")] }),
            Side(Minion(1, 1, cardId: "BG34_Giant_041"), unknown),
            Side(unknown) with { Extras = ["BG32_MagicItem_415"] },
        })
        {
            foreach (var opponent in new[] { false, true })
            {
                var item = Assert.Single(CombatSimulator.Explain(side, opponent));
                Assert.Equal((unknown.CardId, UnsimulatedReason.MissingEffect, opponent), (item.CardId, item.Reason, item.IsOpponent));
            }

            Assert.Equal(1, CombatSimulator.Run(side, Side(), true, new SimOptions { Runs = 1 }).Unsimulated);
        }
    }

    [Fact]
    public void All_pairs_keep_both_parts_without_inventing_secondary_deathrattles()
    {
        var pool = UndeadCreationPool.ForTier(6);
        Assert.Equal(450, pool.Count);
        var registry = EffectRegistry.Default;
        var battlecries = pool.Where(m => m.Mechanics.HasFlag(CardMechanic.Battlecry)).ToList();
        Assert.Equal(7 * 25, battlecries.Count);
        foreach (var pair in pool)
        {
            var effects = registry.EffectsFor(pair);
            Assert.Equal(pair.Mechanics.HasFlag(CardMechanic.Battlecry) ? 1 : 0, effects.Count(e => e.Hooks.HasFlag(Hook.Battlecry)));
            Assert.Equal(pair.Mechanics.HasFlag(CardMechanic.Deathrattle) ? 1 : 0, effects.Count(e => e.Hooks.HasFlag(Hook.Deathrattle)));
        }
    }
}
