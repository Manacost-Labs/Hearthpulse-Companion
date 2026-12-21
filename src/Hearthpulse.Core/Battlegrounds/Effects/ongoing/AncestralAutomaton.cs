using Hearthpulse.Core.Battlegrounds.Effects.Player;

namespace Hearthpulse.Core.Battlegrounds.Effects.Ongoing;

/// <summary>
/// Ancestral Automaton (BG_TTN_401, 3/4 Mech): "Has +4/+2 for each other Ancestral Automaton you've summoned this game
/// (wherever this is)." Golden (6/8): "+8/+4" (patch 37.2.2; it was +3/+2 and +6/+4).
/// </summary>
/// <remarks>
/// Power.log 2026-12-02 (before 37.2.2, so +3/+2 a step): an Automaton is created with its printed stats and gets +3/+2 for each Automaton summoned before it
/// (its enchantment BG_TTN_401e), and every Automaton already on the board gets +3/+2 more; the count is the player
/// enchantment BG_TTN_401pe's TAG_SCRIPT_DATA_NUM_1 (L1226743: the count 1, the new one 3/4 then 6/6, the count 2, another
/// Automaton 5/5 to 8/7). The captured ones already show their bonus. In the fight: the count at capture plus the Automatons
/// summoned since. The count at capture is the local player's player enchantment; the opponent's is hidden, so it comes from
/// what the board shows: a captured Automaton's BG_TTN_401e holds +4 Attack (golden +8) for each other one, so the count is
/// that many plus itself (L1226743, before 37.2.2: NUM_1 3 at a count of 1, a +3 step then); no Automaton on the board, 0.
/// </remarks>
[CardEffect(Id)]
internal sealed class AncestralAutomaton : CombatEffect
{
    public const string Id = "BG_TTN_401";
    public const string CountEnchantment = "BG_TTN_401pe";

    /// <summary>Automatons summoned in this fight (a side counter: no player tag has this name).</summary>
    private const string SummonedKey = "BG_TTN_401:summoned";

    /// <summary>What the Automaton summoners read from the capture besides the boards (coverage matrix).</summary>
    public const string CapturedCount = "число Ancestral Automaton этой игры (зачарование игрока BG_TTN_401pe, NUM_1)";

    /// <summary>The enchantment on each Automaton with its bonus: TAG_SCRIPT_DATA_NUM_1 = +4 Attack (golden +8) per other one.</summary>
    public const string BonusEnchantment = "BG_TTN_401e";

    /// <summary>Automatons the player of <paramref name="side"/> has summoned this game so far.</summary>
    public static int Summoned(Side side) => (KnownCount(side.Info) ?? 0) + side.Counter(SummonedKey);

    /// <summary>
    /// The opponent's count is hidden unless one of their Automatons shows it: their Automaton summoners are then "not
    /// simulated" (missing_input) instead of using a silent 0. Our own side has the player enchantment once there is a count.
    /// </summary>
    public static bool CountHidden(SimSide side) => KnownCount(side) is null;

    // Both versions give +2 Health. An explicit +3/+2 ratio on the starting board identifies the older
    // enchantment. A zero, partial or missing value gives no evidence for changing the current +4/+2.
    private static int AttackStep(SimSide info)
    {
        foreach (var minion in info.Minions)
        {
            if (minion.CardId != Id)
            {
                continue;
            }

            foreach (var bonus in minion.EnchantmentValues)
            {
                if (bonus.CardId == BonusEnchantment && HasEarlierStep(bonus))
                {
                    return 3;
                }
            }
        }

        return 4;
    }

    private static bool HasEarlierStep(SimEnchantment bonus) =>
        bonus.ScriptData1 > 0 && 2L * bonus.ScriptData1 == 3L * bonus.ScriptData2;

    /// <summary>The count at capture: the player enchantment, else what an Automaton on the board shows; null when neither.</summary>
    private static int? KnownCount(SimSide info)
    {
        if (info.PlayerEnchantment(CountEnchantment) is { } count)
        {
            return Math.Max(0, count.ScriptData1);
        }

        int? seen = null;
        foreach (var minion in info.Minions)
        {
            if (minion.CardId != Id)
            {
                continue;
            }

            var others = 0;
            foreach (var enchantment in minion.EnchantmentValues)
            {
                if (enchantment.CardId == BonusEnchantment)
                {
                    var step = (HasEarlierStep(enchantment) ? 3 : 4) * (minion.Golden ? 2 : 1);
                    others = Math.Max(others, enchantment.ScriptData1 / step);
                }
            }

            seen = Math.Max(seen ?? 0, others + 1);
        }

        return seen;
    }

    /// <summary>
    /// A new Automaton for <paramref name="side"/> with its printed stats; <see cref="OnSummoned"/> gives it +4/+2 (golden
    /// +8/+4) for each one summoned before it, as it gives every Automaton summoned in combat.
    /// </summary>
    public static SimMinion Make(Side side, bool golden, string creatorCardId) =>
        Tokens.Make(Id, 3, 4, Tribe.Mech, golden) with { CreatorCardId = creatorCardId };

    // Counter2 holds steps waiting for the next attack declaration.
    public override void OnFightStart(Fight fight, Unit self) => self.Counter2 = 0;

    /// <summary>
    /// Any Automaton summoned in combat - made by a summoner, a Reborn copy, a copy of a dead one - gets the bonus for the
    /// ones summoned before it, on top of what it came with (Power.log 2026-12-15 g5 L1501833: a Reborn copy, 3/4 at 1
    /// Health, gets BG_TTN_401e +8/+4 at a count of 2 and fights as 11 / 5). The bonus is the enchantment, not a stat gain:
    /// no "gains stats" hooks. Then the count goes up.
    /// </summary>
    public override void OnSummoned(Fight fight, Unit self)
    {
        // The removed Automaton already shows its own BG_TTN_401e. At 15.12 12:24 #4/12 a removed 301/188
        // (+232/+116) returned as 309/192 (+240/+120). The next attack started at L1195145. Only then did
        // the late summon count for the whole board, including the copy itself (317/196 at +248/+124).
        var late = LateCopy(self);
        self.Counter2 = late ? 1 : 0;
        var others = Math.Max(0, Summoned(self.Side) - self.Counter2);
        var shown = self.Spec.ShowsGameBonuses ? self.Spec.EnchantmentValues.FirstOrDefault(e => e.CardId == BonusEnchantment) : null;
        if (late && shown is null)
        {
            // Older captures omitted the removed unit's enchantments. Count only summons since capture and
            // its visible Start of Combat Reborn copy (07.12 23:00 #8, 40/22 to 43/24 before the next attack).
            var reborn = self.Spec.Reborn && self.Side.Info.Minions.Any(m => m.CardId == Id && m.CreatorCardId == Id);
            others = Math.Min(others, self.Side.Counter(SummonedKey) + (reborn ? 1 : 0));
        }

        Grow(fight, self, others, shown);
        self.Side.AddCounter(SummonedKey, 1);
    }

    public override void AfterFriendlySummoned(Fight fight, Unit self, Unit summoned)
    {
        if (summoned.CardId != Id)
        {
            return;
        }

        // 08.12 21:43 #8, events 17–26: the Builder's token enters with its bonus. An older Automaton
        // still shows 10/14 at attack declaration, then grows to 13/16 before dealing damage.
        // An intervening summon trigger can flush the update sooner. 14.12 22:05 #4/15, events 136–142:
        // Banana Slamma across the board starts its trigger and the old Automaton goes from 143 to 147.
        if (LateCopy(summoned) || (summoned.Spec.CreatorCardId == PrototypeBuilder.Id && (self.Enemy.Hooks & Hook.AfterSummon) == 0))
        {
            self.Counter2++;
            return;
        }

        Grow(fight, self, 1);
    }

    public override void OnFriendlyAttack(Fight fight, Unit self, Unit attacker, Unit target) => FinishLateSummon(fight, self);

    public override void OnFriendlyAttacked(Fight fight, Unit self, Unit defender, Unit attacker) => FinishLateSummon(fight, self);

    private static bool LateCopy(Unit minion) => minion.Spec.ShowsGameBonuses && minion.Spec.CreatorCardId == RapidReanimation.Id;

    private static void FinishLateSummon(Fight fight, Unit self)
    {
        if (self.Counter2 > 0)
        {
            Grow(fight, self, self.Counter2);
            self.Counter2 = 0;
        }
    }

    private static void Grow(Fight fight, Unit self, int steps, SimEnchantment? shown = null)
    {
        var scale = self.Pick(1, 2) * steps;
        var attack = Math.Max(0, AttackStep(self.Side.Info) * scale - (shown?.ScriptData1 ?? 0));
        var health = Math.Max(0, 2 * scale - (shown?.ScriptData2 ?? 0));
        fight.GiveGameBonus(self, attack, health);
    }
}

/// <summary>
/// Auto Assembler (BG32_172, 2/2 Mech): "Magnetic. Deathrattle: Summon an Ancestral Automaton." Golden: "a Golden Ancestral
/// Automaton". Magnetized, its Deathrattle goes with the enchantment BG32_172e (golden: BG32_172_Ge) onto the Mech.
/// </summary>
[CardEffect("BG32_172")]
[CardEffect("BG32_172e")]
internal sealed class AutoAssembler : CombatEffect
{
    public const string Id = "BG32_172";

    public override string? CapturedInput => AncestralAutomaton.CapturedCount;

    public override bool LacksOpponentInput(SimSide side) => AncestralAutomaton.CountHidden(side);

    public override void Deathrattle(Fight fight, Unit self) =>
        fight.SummonAt(self, AncestralAutomaton.Make(self.Side, self.CardId == Id && self.Golden, Id));
}

/// <summary>Auto Assembler's golden Magnetic Deathrattle on another Mech (BG32_172_Ge): "Summon a Golden Ancestral Automaton."</summary>
[CardEffect("BG32_172_Ge")]
internal sealed class AutoAssemblerGolden : CombatEffect
{
    public override string? CapturedInput => AncestralAutomaton.CapturedCount;

    public override bool LacksOpponentInput(SimSide side) => AncestralAutomaton.CountHidden(side);

    public override void Deathrattle(Fight fight, Unit self) =>
        fight.SummonAt(self, AncestralAutomaton.Make(self.Side, golden: true, AutoAssembler.Id));
}
