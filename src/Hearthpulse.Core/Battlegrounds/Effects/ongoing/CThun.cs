namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// C'Thun (BGFYM_000), the Deity: "After this awakens, give this minion's stats split amongst your other minions."
/// Golden: "give double this minion's stats". When C'Thun is summoned (it awakens), its Attack and its Health (golden:
/// doubled) are each split evenly among the other living friendly minions: every one gets the whole part, and the
/// remainder goes +1 at a time to random different ones, Attack and Health each on their own
/// (<see cref="ChoiceKind.StatSplitAttack"/>, <see cref="ChoiceKind.StatSplitHealth"/>). C'Thun keeps its own stats. With
/// no other minion nothing happens. See <see cref="DeityEffect"/> for how it awakens.
/// </summary>
/// <remarks>
/// The remainder is random, not the left-most minions (real logs, patch 37.2.2): Power.log 2026-12-15 12:24 game 4 fight
/// 9, C'Thun 157/85 over three minions, the +1 Attack went to the middle one and the +1 Health to the right-most; 15:06
/// game 3 fight 7, Health 14 over five, the minion left without the extra point was the third. The log of 15.11.2026
/// (726/793 over three, +1 Health to the left-most) fits too. It changes at most one point per minion.
/// <para>
/// The split comes after the other minions' "whenever you summon" triggers (<see cref="CombatEffect.AfterThisSummoned"/>):
/// in 2026-12-15 12:24 game 2 fight 7, Erupting Eyestalk first gave the new C'Thun 43/22 +2/+1, and C'Thun split 45/23.
/// When the death has Reborn, the copy can share the split. 09.12 08:54 #11, events 64–75: C'Thun awakens,
/// Faceless Necromancer returns, then all four recipients get +163 Attack. Also #10, #13 and 05.12 14:36 #11.
/// </para>
/// </remarks>
[CardEffect(Tokens.CThunId)]
internal sealed class CThun : DeityEffect
{
    protected override CardMechanic Mechanics => CardMechanic.None;

    public override void OnFightStart(Fight fight, Unit self)
    {
        base.OnFightStart(fight, self);
        if (!self.IsExtra) self.Counter = 0;
    }

    public override void AfterThisSummoned(Fight fight, Unit self)
    {
        if (fight.HasRebornThisPhase(self.Side))
        {
            // Only the summoned minion holds this flag. The off-board holder counts deaths in Counter.
            self.Counter = 1;
            return;
        }

        Split(fight, self);
    }

    public override void AfterDeathPhase(Fight fight, Unit self)
    {
        base.AfterDeathPhase(fight, self);
        if (!self.IsExtra && self.Counter == 1)
        {
            self.Counter = 0;
            Split(fight, self);
        }
    }

    private static void Split(Fight fight, Unit self)
    {
        var others = fight.Alive(self.Side, Tribe.All, self);
        if (others.Count == 0)
        {
            return;
        }

        var factor = self.Pick(1, 2);
        var attack = Math.Max(0, self.Attack) * factor;
        var health = Math.Max(0, self.Health) * factor;
        var count = others.Count;
        var attackExtra = Remainder(fight, self, others, attack % count, ChoiceKind.StatSplitAttack);
        var healthExtra = Remainder(fight, self, others, health % count, ChoiceKind.StatSplitHealth);
        for (var i = 0; i < count; i++)
        {
            var attackPart = attack / count + (attackExtra?[i] == true ? 1 : 0);
            var healthPart = health / count + (healthExtra?[i] == true ? 1 : 0);
            if (attackPart != 0 || healthPart != 0)
            {
                fight.Buff(others[i], attackPart, healthPart);
            }
        }
    }

    /// <summary>Which of <paramref name="others"/> get one of the <paramref name="points"/> left over (null: none).</summary>
    private static bool[]? Remainder(Fight fight, Unit self, List<Unit> others, int points, ChoiceKind kind)
    {
        if (points == 0)
        {
            return null;
        }

        var extra = new bool[others.Count];
        var candidates = new List<Unit>(others.Count);
        for (var point = 0; point < points; point++)
        {
            candidates.Clear();
            for (var i = 0; i < others.Count; i++)
            {
                if (!extra[i])
                {
                    candidates.Add(others[i]);
                }
            }

            extra[others.IndexOf(candidates[fight.Choose(kind, self, candidates)])] = true;
        }

        return extra;
    }
}
