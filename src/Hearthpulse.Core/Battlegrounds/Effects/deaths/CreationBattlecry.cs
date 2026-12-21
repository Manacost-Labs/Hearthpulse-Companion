namespace Hearthpulse.Core.Battlegrounds.Effects.Deaths;

/// <summary>Battlecries on the second part of an Undead Creation. Its first part supplies the unit's CardId.</summary>
internal sealed class CreationBattlecry(Action<Fight, Unit> trigger) : CombatEffect
{
    // MODULAR_ENTITY_PART_1 dbf ids. Text and membership are checked against cards-260747.json.
    private static readonly Dictionary<int, CreationBattlecry> Effects = new()
    {
        [98735] = new(CrazedAlchemist),
        [99578] = new(FallenSunCleric),
        [113913] = new((fight, self) => fight.SummonAt(self, Tokens.Skeleton(self.Golden))), // Museum Mummy
        [134593] = new((fight, self) => Spells.Get37.Cards(fight, self, "BG37_900", self.Pick(1, 2))), // Patrolling Gargoyle
        [99201] = new((fight, self) => fight.SummonAt(self, Tokens.Skeleton(), 2)), // Grim Necromancer
        [99161] = new(SunborneValkyr),
        [95253] = new(PossessiveBanshee),
    };

    internal static CreationBattlecry? For(int part) => Effects.GetValueOrDefault(part);

    public override void Battlecry(Fight fight, Unit self) => trigger(fight, self);

    private static void FallenSunCleric(Fight fight, Unit self)
    {
        if (fight.RandomFriendly(self) is { } target) fight.Buff(target, 1, 1);
    }

    private static void SunborneValkyr(Fight fight, Unit self)
    {
        var (left, right) = fight.Neighbours(self);
        if (left is { IsAlive: true }) fight.Buff(left, 0, 2);
        if (right is { IsAlive: true }) fight.Buff(right, 0, 2);
    }

    // The text of these two targeting arrows allows either side. As for other triggered Battlecries,
    // the source cannot choose itself. No combat in the December sample shows this choice.
    private static Unit? OtherMinion(Fight fight, Unit self, Tribe tribe)
    {
        var targets = fight.Alive(self.Side, tribe, except: self);
        targets.AddRange(fight.Alive(self.Enemy, tribe));
        return fight.RandomOf(targets, self);
    }

    private static void CrazedAlchemist(Fight fight, Unit self)
    {
        if (OtherMinion(fight, self, Tribe.All) is { } target) fight.SetStats(target, target.Health, target.Attack);
    }

    private static void PossessiveBanshee(Fight fight, Unit self)
    {
        if (OtherMinion(fight, self, Tribe.Undead) is { } target) fight.Buff(target, self.Pick(2, 4), self.Pick(7, 14));
    }
}
