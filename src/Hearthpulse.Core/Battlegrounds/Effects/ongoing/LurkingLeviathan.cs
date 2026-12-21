namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// Lurking Leviathan (BG35_602): "Whenever you summon a Beast, give it +{1} Attack and improve this permanently."
/// Printed {1} is 3 (golden 6; patch 37.2 made it 2 and 4, 37.2.2 put it back to 3 and 6). The current bonus is the captured TAG_SCRIPT_DATA_NUM_2
/// (kept in <see cref="Unit.Counter2"/>; 2 on every Leviathan of the log of 2026-12-02, before 37.2.2); a Leviathan summoned in combat
/// starts at the printed value. Power.log 14.12 22:05 #4/7: the two Cublings get +3 then +6. NUM_1 (the accumulated
/// improvement) and NUM_2 (the next bonus) become 3/6 and 6/9, L866155–162 and L866231–238. The golden step follows
/// its doubled printed bonus.
/// </summary>
[CardEffect("BG35_602")]
internal sealed class LurkingLeviathan : CombatEffect
{
    public override void WheneverFriendlySummoned(Fight fight, Unit self, Unit summoned)
    {
        if (!summoned.Is(Tribe.Beast) || !summoned.IsOnBoard)
        {
            return;
        }

        var bonus = self.Counter2 > 0 ? self.Counter2 : self.Pick(3, 6);
        fight.Buff(summoned, bonus, 0);
        self.Counter2 = bonus + self.Pick(3, 6);
    }
}
