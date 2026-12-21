namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

[CardEffect("BG26_RLK_824")]
internal sealed class ArmsDealer : CombatEffect
{
    public override void AfterFriendlySummoned(Fight fight, Unit self, Unit summoned)
    {
        if (summoned.Is(Tribe.Undead))
        {
            fight.Buff(summoned, 1, 0);
        }
    }
}

[CardEffect("BG33_115")]
internal sealed class RideOrDie : CombatEffect
{
    public override StatDelta AuraFor(Fight fight, Unit self, Unit other) =>
        other != self && other.Is(Tribe.Undead) ? new StatDelta(self.Pick(1, 2), 0) : default;
}

[CardEffect("BG26_tt_004")]
internal sealed class FlesheatingGhoul : CombatEffect
{
    public override void AfterFriendlyDeath(Fight fight, Unit self, Unit dead) => fight.Buff(self, 1, 0);

    public override void AfterEnemyDeath(Fight fight, Unit self, Unit dead) => fight.Buff(self, 1, 0);
}

[CardEffect("BG25_005")]
internal sealed class JellyBelly : CombatEffect
{
    public override void AfterFriendlyReborn(Fight fight, Unit self, Unit reborn) =>
        fight.Buff(self, self.Pick(2, 4), self.Pick(3, 6));
}

[CardEffect("BG25_003")]
internal sealed class RelentlessSentry : AvengeEffect
{
    protected override int Threshold(Unit self) => 4;

    protected override void Avenge(Fight fight, Unit self) => fight.GiveKeywords(self, Keyword.Taunt | Keyword.Reborn);
}

[CardEffect("BG25_014")]
internal sealed class HungeringAbomination : AvengeEffect
{
    protected override int Threshold(Unit self) => 1;

    protected override void Avenge(Fight fight, Unit self) => fight.Buff(self, self.Pick(1, 2), self.Pick(2, 4));
}

[CardEffect("BG33_113")]
internal sealed class CampfireShadow : CombatEffect
{
    public override void OnAttack(Fight fight, Unit self, Unit target)
    {
        var cards = fight.Alive(self.Side.Enemy).Select(enemy => enemy.Spec).ToArray();
        if (cards.Length == 0)
        {
            return;
        }

        // Golden gets two copies of the same enemy, from a single draw.
        var picked = cards[fight.Choose(ChoiceKind.RandomCard, self, cards)];
        for (var n = self.Pick(1, 2); n > 0; n--)
        {
            fight.AddToHand(self.Side, picked.CardId, picked.PlainCopy());
        }
    }
}
