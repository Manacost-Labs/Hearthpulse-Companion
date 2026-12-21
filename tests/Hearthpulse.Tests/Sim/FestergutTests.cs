using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

public sealed class FestergutTests
{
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
