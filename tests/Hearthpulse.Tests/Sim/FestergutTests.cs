using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

public sealed class FestergutTests
{
    [Theory]
    [InlineData("BG34_Giant_590", 0, true)]
    [InlineData("BG25_HERO_100_Buddy", 0, true)]
    [InlineData("BG34_Giant_590", 3, false)]
    public void A_festergut_returned_by_salvager_uses_its_owners_tavern_tier(string id, int tier, bool estimated)
    {
        var saved = Minion(1, 1, cardId: id);
        var salvager = Minion(1, 1, cardId: "BG31_999") with { Remembered = [saved] };
        var side = Side(salvager) with { TavernTier = tier };
        var fight = Fight(side, Side(Minion(2, 2)), oursFirst: false);
        Assert.Contains(fight.Log, line => line.StartsWith($"summoned our {id} ", StringComparison.Ordinal));
        foreach (var opponent in new[] { false, true })
        {
            var estimates = CombatSimulator.ExplainEstimates(side, opponent);
            Assert.Equal(estimated, estimates.Any(e => e.Input == SimInputs.CreationTier));
            var odds = CombatSimulator.Run(opponent ? Side() : side, opponent ? side : Side(), true, new SimOptions { Runs = 1 });
            Assert.Equal(estimated ? 1 : 0, odds.Estimated);
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void Only_the_minions_a_salvager_can_actually_return_require_inputs(bool golden, bool relevant)
    {
        var ship = Minion(2, 6, cardId: "BG34_Giant_074t", mechanics: CardMechanic.Deathrattle);
        var salvager = Minion(1, 1, cardId: "BG31_999", golden: golden) with
        {
            Remembered = [Minion(1, 1, cardId: "BG31_999"), Minion(1, 1), ship, Minion(1, 1, cardId: "BG34_Giant_590")],
        };
        var side = Side(salvager);
        var missing = CombatSimulator.Explain(side, false);
        Assert.Equal(relevant, missing.Any(m => m.CardId == ship.CardId && m.Reason == UnsimulatedReason.MissingInput));
        Assert.Equal(relevant ? 1 : 0, CombatSimulator.Run(side, Side(), true, new SimOptions { Runs = 1 }).Unsimulated);
        Assert.Empty(CombatSimulator.ExplainEstimates(side, false));
        Assert.Equal(relevant, CombatSimulator.ExplainEstimates(side, true).Any(e => e.Input == SimInputs.ShipCrew));
        Assert.Equal(relevant ? 1 : 0, CombatSimulator.Run(Side(), side, true, new SimOptions { Runs = 1 }).Estimated);
    }

    [Theory]
    [InlineData("BG25_HERO_103p", 7, true)]
    [InlineData("BG25_HERO_103p", 6, false)]
    [InlineData("BG35_MagicItem_732", 2, true)]
    [InlineData("BG_OTHER", 2, false)]
    public void Only_owed_minions_of_return_effects_can_draw_from_the_creation_pool(string extra, int count, bool expected)
    {
        var side = Side([.. Enumerable.Repeat(Minion(1, 1), count)]) with
        {
            Extras = [extra],
            RemovedByExtras = new Dictionary<string, IReadOnlyList<SimMinion>> { [extra] = [Minion(1, 1, cardId: "BG34_Giant_590")] },
        };
        Assert.Equal(expected, CombatSimulator.ExplainEstimates(side, false).Any(e => e.Input == SimInputs.CreationTier));
        var returned = side with { Minions = [Minion(1, 1) with { CreatorCardId = extra }, .. side.Minions.Skip(1)] };
        Assert.Empty(CombatSimulator.ExplainEstimates(returned, false));
    }

    [Theory]
    [InlineData("BG34_Giant_590", 0, 1)]
    [InlineData("BG25_HERO_100_Buddy", 0, 1)]
    [InlineData("BG34_Giant_590", 6, 0)]
    [InlineData("BG25_HERO_100_Buddy", 3, 0)]
    public void The_full_pool_fallback_is_visible_even_without_a_tracker(string id, int tier, int expected)
    {
        var side = Side(Minion(1, 1, cardId: id)) with { TavernTier = tier };
        var estimates = CombatSimulator.ExplainEstimates(side, isOpponent: false);
        Assert.Equal(expected, estimates.Count);
        Assert.Equal(expected, CombatSimulator.Run(side, Side(), true, new SimOptions { Runs = 1 }).Estimated);
        Assert.Equal(expected, CombatSimulator.Run(Side(), side, true, new SimOptions { Runs = 1 }).Estimated);
    }

    [Theory]
    [InlineData("BG34_Giant_590", true, 2)]
    [InlineData("BG34_Giant_328", false, 4)]
    public void When_only_one_summon_fits_the_other_draws_are_hand_choices(string id, bool golden, int count)
    {
        var ours = Side([Minion(1, 1, Keyword.Taunt, id, golden: golden), .. Enumerable.Repeat(Minion(0, 5), 6)]);
        var chooser = new CapacityChoices();
        var fight = new Fight(ours, Side(Minion(1, 1)), EffectRegistry.Default, chooser, trace: true);
        fight.Run(false, 0);

        Assert.Equal(7, fight.Ours.Count);
        Assert.Equal(count, fight.Ours.Hand.Count);
        Assert.Equal(ChoiceKind.RandomSummon, chooser.Draws[0]);
        Assert.Equal(count, chooser.Draws.Count);
        Assert.All(chooser.Draws.Skip(1), kind => Assert.Equal(ChoiceKind.RandomCard, kind));
    }

    private sealed class CapacityChoices : ICombatChooser
    {
        public List<ChoiceKind> Draws { get; } = [];

        public int Choose(Fight fight, in CombatChoice choice)
        {
            if (choice.Kind is ChoiceKind.RandomCard or ChoiceKind.RandomSummon) Draws.Add(choice.Kind);
            return 0;
        }
    }

    [Theory]
    [InlineData("BG25_HERO_100_Buddy", false, 1)]
    [InlineData("BG34_Giant_590", false, 1)]
    [InlineData("BG25_HERO_100_Buddy", true, 2)]
    [InlineData("BG34_Giant_590", true, 2)]
    public void Each_creation_is_summoned_and_the_same_combination_goes_to_hand(string id, bool golden, int count)
    {
        var ours = Side(Minion(1, 1, cardId: id, golden: golden)) with { TavernTier = 4 };
        var chooser = new Creations();
        var fight = new Fight(ours, Side(Minion(1, 1)), EffectRegistry.Default, chooser, trace: true);
        fight.Run(true, 0);

        Assert.Equal(count, chooser.Picks);
        Assert.Equal(count, fight.Ours.Count);
        Assert.Equal(count, fight.Ours.Hand.Count);
        for (var i = 0; i < count; i++)
        {
            var summoned = fight.Ours.Minions[i].Spec;
            Assert.Equal(summoned, fight.Ours.Hand[i]);
            Assert.NotSame(summoned, fight.Ours.Hand[i]);
            Assert.False(summoned.Golden);
            Assert.Equal(4, summoned.TechLevel);
        }

        // 14.12 #5/6. Plagued Tidewalker (2/7) + Crazed Alchemist (2/2).
        var first = fight.Ours.Hand[0];
        Assert.Equal((4, 9, Keyword.Venomous, CardMechanic.Battlecry), (first.Attack, first.Health, first.Keywords, first.Mechanics));
        Assert.Equal(Tribe.Undead | Tribe.Murloc, first.Tribes);
        if (golden)
        {
            // #5/7. Campfire Shadow (4/2) + Bone Wraith (2/5).
            var second = fight.Ours.Hand[1];
            Assert.Equal((6, 7, Keyword.Taunt | Keyword.Reborn, CardMechanic.Rally), (second.Attack, second.Health, second.Keywords, second.Mechanics));
            Assert.Equal((6, 1, Keyword.Taunt), (second.RebornCopy().Attack, second.RebornCopy().Health, second.RebornCopy().Keywords));
        }
    }

    private sealed class Creations : ICombatChooser
    {
        public int Picks { get; private set; }

        public int Choose(Fight fight, in CombatChoice choice)
        {
            if (choice.Kind != ChoiceKind.RandomSummon)
            {
                return 0;
            }

            var candidates = choice.Cards!;
            Assert.All(candidates, card => Assert.InRange(card.TechLevel, 1, 4));
            var pick = Picks++ == 0
                ? candidates.Single(c => c.CardId == "BG26_361" && c.Attack == 4 && c.Health == 9 && c.Mechanics.HasFlag(CardMechanic.Battlecry))
                : candidates.Single(c => c.CardId == "BG33_113" && c.Attack == 6 && c.Health == 7 && c.Taunt && c.Reborn);
            return candidates.ToList().IndexOf(pick);
        }
    }
}
