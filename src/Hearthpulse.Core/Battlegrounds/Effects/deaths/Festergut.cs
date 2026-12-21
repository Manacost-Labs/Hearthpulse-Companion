namespace Hearthpulse.Core.Battlegrounds.Effects.Deaths;

/// <summary>Festergut and Timewarped Festergut summon and get one random Undead Creation (golden: two).</summary>
[CardEffect("BG25_HERO_100_Buddy")]
[CardEffect("BG34_Giant_590")]
internal sealed class Festergut : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var candidates = UndeadCreationPool.ForTier(self.Side.Info.TavernTier);
        var place = self;
        for (var n = self.Pick(1, 2); n > 0; n--)
        {
            // The very same pair goes into hand. The summon attempt matters even on a full board (Catacomb Crasher).
            var kind = self.Side.IsFull ? ChoiceKind.RandomCard : ChoiceKind.RandomSummon;
            var creation = candidates[fight.Choose(kind, self, candidates)];
            if (fight.SummonAt(place, creation) is { } summoned && self.IsOnBoard)
            {
                place = summoned;
            }

            fight.AddToHand(self.Side, creation.CardId, creation with { });
        }
    }
}

/// <summary>
/// The first offer supplies the card whose combat effects run. The second adds stats, keywords and possibly Battlecry.
/// Power.log 14.12 22:05 #5/7: Campfire Shadow + Bone Wraith = a 6/7 Taunt, Reborn with Campfire Shadow's Rally.
/// The two offers are tier limited. Assume uniform independent picks within them (see docs/bg-sim-calibration.md).
/// </summary>
internal static partial class UndeadCreationPool
{
    private readonly record struct Part(int DbfId, string CardId, int Attack, int Health, int Tier,
                                         Tribe Tribes, Keyword Keywords, CardMechanic Mechanics);

    // Share immutable specs between simulations. Draw once from the Cartesian product so a replay can look up the
    // pair using just the public summon, without needing either of the player's sets of offered cards.
    private static readonly SimMinion[][] Pools = Build();

    public static IReadOnlyList<SimMinion> ForTier(int tier) => Pools[tier is >= 1 and <= 6 ? tier - 1 : 5];

    private static SimMinion[][] Build()
    {
        var all = new List<SimMinion>(Parts.Primary.Length * Parts.Secondary.Length);
        foreach (var first in Parts.Primary)
        {
            foreach (var second in Parts.Secondary)
            {
                all.Add(SimMinion.Create(first.CardId, first.Attack + second.Attack, first.Health + second.Health,
                    first.Tribes | second.Tribes, first.Keywords | second.Keywords, mechanics: first.Mechanics | second.Mechanics) with
                {
                    TechLevel = Math.Max(first.Tier, second.Tier),
                    CreationPart = second.DbfId,
                });
            }
        }

        return Enumerable.Range(1, 6).Select(tier => all.Where(card => card.TechLevel <= tier).ToArray()).ToArray();
    }
}
