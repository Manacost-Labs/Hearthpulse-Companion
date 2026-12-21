using Hearthpulse.Core.Battlegrounds.Effects.Secrets;

namespace Hearthpulse.Core.Battlegrounds.Effects.Deaths;

// Cards that can supply the combat effect of an Undead Creation even when absent from the Tavern.
[CardEffect("BG_RLK_957")]
internal sealed class WailingBanshee : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        if (fight.RandomFriendly(self, Tribe.Undead, includeSelf: true) is { } target)
        {
            fight.Buff(target, 2, 1);
        }
    }
}

[CardEffect("BG26_RLK_833")]
internal sealed class FoulEgg : CombatEffect
{
    private static readonly SimMinion Chicken = SimMinion.Create("BG_RLK_833t", 3, 3, Tribe.Undead | Tribe.Beast) with { TechLevel = 1 };

    public override void Deathrattle(Fight fight, Unit self) => fight.SummonAt(self, Chicken);
}

[CardEffect("BG26_GIL_513")]
internal sealed class LostSpirit : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self) => DeathKit.BuffAll(fight, self.Side, Tribe.All, 1, 0);
}

[CardEffect("BG28_306")]
internal sealed class SteadfastSpirit : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self) =>
        DeathKit.BuffAll(fight, self.Side, Tribe.All, self.Pick(1, 2), self.Pick(1, 2));
}

[CardEffect("BG28_304")]
internal sealed class Moroes : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self) =>
        DeathKit.BuffAll(fight, self.Side, Tribe.Undead, self.Pick(4, 8), self.Pick(6, 12));
}

[CardEffect("BG26_LOOT_534")] // Gilded Gargoyle
[CardEffect("BG_LOE_012")] // Tomb Pillager
[CardEffect("BG33_111")] // Carapace Raiser
internal sealed class UndeadSpellOnDeath : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var card = self.CardId == "BG33_111" ? "BG33_112" : "TB_BaconShop_HP_008a";
        for (var n = self.Pick(1, 2); n > 0; n--)
        {
            fight.AddToHand(self.Side, card);
        }
    }
}

[CardEffect("BG26_ICC_065")]
internal sealed class BoneBaron : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        for (var i = 0; i < 2; i++)
        {
            fight.AddToHand(self.Side, Tokens.SkeletonId, Tokens.Skeleton() with { });
        }
    }
}

[CardEffect("BG26_ICC_027")]
internal sealed class BoneDrake : CombatEffect
{
    public override void Deathrattle(Fight fight, Unit self)
    {
        var tier = self.Side.Info.TavernTier;
        var pool = MinionPool.Minions.Where(m => (m.Tribes & Tribe.Dragon) != 0 && (tier == 0 || m.TechLevel <= tier)).ToArray();
        if (pool.Length > 0)
        {
            var dragon = pool[fight.Choose(ChoiceKind.RandomCard, self, pool)];
            fight.AddToHand(self.Side, dragon.CardId, dragon with { });
        }
    }
}
