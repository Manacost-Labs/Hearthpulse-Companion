using Hearthpulse.Core.Battlegrounds.Effects.Spells;

namespace Hearthpulse.Core.Battlegrounds.Effects.Deaths;

/// <summary>
/// Cunning (BG37_321e). The enchantment alone is still missing_input. On 06.12 00:39 #6–8 and #10
/// NUM_1 referred to a friendly minion on the board, NUM_2 was its dbf id. Match both before copying
/// any effect. The referenced minion may die first. Nothing is looked up in either player's hand.
/// </summary>
internal sealed class CunningChameleon : CombatEffect
{
    public const string Enchantment = "BG37_321e";
    public static readonly CunningChameleon Instance = new();

    public override void OnFightStart(Fight fight, Unit self)
    {
        foreach (var copy in self.Spec.EnchantmentValues)
        {
            if (copy.CardId != Enchantment || copy.ScriptData1 <= 0 || copy.CreatorEntityId <= 0 || copy.CreatorEntityId != self.Spec.EntityId)
            {
                continue;
            }

            var card = copy.ScriptData2 switch
            {
                136125 => "BG37_326", // Flying Monkey
                90425 => "BG23_318",  // Leeroy the Reckless
                136214 => "BG37_330", // U'cha the Mighty
                98831 => "BG26_800",  // Manasaber
                _ => null,
            };
            foreach (var source in self.Side.Minions)
            {
                if (source.Spec.EntityId != copy.ScriptData1 || source.CardId != card || source.Golden)
                {
                    continue;
                }

                foreach (var effect in source.Effects)
                {
                    // Copy only the card's printed Deathrattle, without its enchantments or other hooks.
                    if (effect is FlyingMonkey or LeeroyTheReckless or UchaTheMighty or Manasaber)
                    {
                        self.AddEffect(new Copied(source, effect));
                        break;
                    }
                }

                break;
            }
        }
    }

    private sealed class Copied(Unit source, CombatEffect effect) : CombatEffect
    {
        public override void Deathrattle(Fight fight, Unit self)
        {
            // The Chameleon supplies the slot and the killer. The discovered card supplies the numbers.
            switch (effect)
            {
                case UchaTheMighty: UchaTheMighty.SummonMonkey(fight, self, source); break;
                case Manasaber: Manasaber.SummonCublings(fight, self, source); break;
                case FlyingMonkey: effect.Deathrattle(fight, source); break;
                case LeeroyTheReckless: effect.Deathrattle(fight, self); break;
            }
        }
    }
}
