using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Ongoing;

/// <summary>
/// "Whenever a friendly minion gains a Bonus Keyword" (Driftaway Djinni, Desert Duelist, Voidtouched Geopriestess) and
/// Defense Mechanism, which gives Divine Shield. The test Rally gives the right-most friendly minion Taunt and Divine
/// Shield at once (two gains, once: later Rallies give nothing new); their 0/1000 never attacks. Every random pick is the
/// first candidate; results are worked out by hand in each comment.
/// </summary>
public sealed class BonusKeywordTriggerTests
{
    private static SimSide Giver(SimMinion right) => Side(Minion(1, 100, cardId: Pool37Test.GiveTauntAndShield), right);

    private static SimSide Wall => Side(Minion(0, 1000, cardId: "W"));

    private static List<(int, int)> Stats(IEnumerable<SimMinion> minions) => minions.Select(m => (m.Attack, m.Health)).ToList();

    [Theory]
    [InlineData(false, 12, 13)]
    [InlineData(true, 24, 26)]
    public void Driftaway_djinni_grows_once_per_keyword_gained(bool golden, int attack, int health)
    {
        // Djinni 6/5 gains Taunt and Divine Shield: 2 × +3/+4 → 12/13. Golden 12/10: 2 × twice → 24/26.
        var djinni = Minion(golden ? 12 : 6, golden ? 10 : 5, cardId: "BG37_887", tribes: Tribe.Elemental, golden: golden);
        var result = Fight(Giver(djinni), Wall, oursFirst: true, Effects(typeof(DriftawayDjinni), typeof(RallyGiveTauntAndShield)));

        Assert.Equal((attack, health), Stats(result.Ours)[1]);
        Assert.True(result.Ours[1].Taunt && result.Ours[1].DivineShield);
    }

    [Fact]
    public void Driftaway_djinni_reads_its_numbers_from_script_data()
    {
        // Script data 2/2: 2 × +2/+2 → 10/9.
        var djinni = Minion(6, 5, cardId: "BG37_887", tribes: Tribe.Elemental) with { ScriptData1 = 2, ScriptData2 = 2 };
        var result = Fight(Giver(djinni), Wall, oursFirst: true, Effects(typeof(DriftawayDjinni), typeof(RallyGiveTauntAndShield)));

        Assert.Equal((10, 9), Stats(result.Ours)[1]);
    }

    [Theory]
    [InlineData(false, 13, 112, 18, 18)]
    [InlineData(true, 25, 124, 36, 36)]
    public void Desert_duelist_buffs_every_friendly_minion_per_keyword_gained(bool golden, int giverAttack, int giverHealth, int attack, int health)
    {
        // Two gains: 2 × +6/+6 to both (golden: 4 ×). Giver 1/100 → 13/112, Duelist 6/6 → 18/18.
        var duelist = Minion(golden ? 12 : 6, golden ? 12 : 6, cardId: "BG37_888", tribes: Tribe.Elemental, golden: golden);
        var result = Fight(Giver(duelist), Wall, oursFirst: true, Effects(typeof(DesertDuelist), typeof(RallyGiveTauntAndShield)));

        Assert.Equal([(giverAttack, giverHealth), (attack, health)], Stats(result.Ours));
    }

    [Theory]
    [InlineData(false, 5, 104, 5, 7)]
    [InlineData(true, 9, 108, 10, 14)]
    public void Voidtouched_geopriestess_plays_blood_gems_on_the_other_friendly_minions(bool golden, int giverAttack, int giverHealth, int attack, int health)
    {
        // Two gains, each 2 Blood Gems of +1/+1 on the giver: +4/+4. Golden: 4 gems a gain, +8/+8. Patch 37.2.2: "your other
        // minions", so the Priestess keeps its stats (it was "all your minions").
        var priestess = Minion(golden ? 10 : 5, golden ? 14 : 7, cardId: "BG37_034", tribes: Tribe.Quilboar, golden: golden);
        var result = Fight(Giver(priestess), Wall, oursFirst: true, Effects(typeof(VoidtouchedGeopriestess), typeof(RallyGiveTauntAndShield)));

        Assert.Equal([(giverAttack, giverHealth), (attack, health)], Stats(result.Ours));
    }

    [Fact]
    public void Voidtouched_geopriestess_uses_the_players_blood_gem_value()
    {
        // Blood Gem bonus +1/+1: each gem +2/+2, two gains × 2 gems: +8/+8. Giver 9/108; the Priestess (not "other") 5/7.
        var ours = Giver(Minion(5, 7, cardId: "BG37_034", tribes: Tribe.Quilboar)) with
        {
            Tags = new Dictionary<string, int> { ["BACON_BLOODGEMBUFFATKVALUE"] = 1, ["BACON_BLOODGEMBUFFHEALTHVALUE"] = 1 },
        };
        var result = Fight(ours, Wall, oursFirst: true, Effects(typeof(VoidtouchedGeopriestess), typeof(RallyGiveTauntAndShield)));

        Assert.Equal([(9, 108), (5, 7)], Stats(result.Ours));
    }

    [Fact]
    public void A_poisoned_djinni_cannot_revive_from_mecherels_shield()
    {
        var (fight, djinni) = CleaveBesideShield(Minion(6, 5, cardId: "BG37_887"), Keyword.Venomous);

        var attacker = Assert.Single(fight.Theirs.Minions);
        Assert.False(attacker.Venomous);
        Assert.Same(attacker, djinni.Killer);
        Assert.DoesNotContain(djinni, fight.Ours.Minions);
        Assert.Equal((6, 0), (djinni.Attack, djinni.Health));
    }

    [Theory]
    [InlineData(Keyword.Poisonous, 3, false)]
    [InlineData(Keyword.None, 5, false)]
    [InlineData(Keyword.None, 6, false)]
    [InlineData(Keyword.None, 4, true)]
    public void Djinni_must_survive_the_hit_to_gain_stats(Keyword keyword, int attack, bool survives)
    {
        var (fight, djinni) = CleaveBesideShield(Minion(6, 5, cardId: "BG37_887"), keyword, attack);

        Assert.Equal(survives, fight.Ours.Minions.Contains(djinni));
        if (survives) Assert.Equal((9, 5), (djinni.Attack, djinni.Health));
    }

    [Theory]
    [InlineData("BG37_888", Keyword.Venomous, 0)]
    [InlineData("BG37_888", Keyword.None, 6)]
    [InlineData("BG37_034", Keyword.Venomous, 0)]
    [InlineData("BG37_034", Keyword.None, 2)]
    public void Only_a_living_duelist_or_geopriestess_can_buff_the_survivors(string card, Keyword keyword, int bonus)
    {
        // The extra Djinni still sees the shield even if the observer on the left dies.
        var source = Minion(6, card == "BG37_888" ? 6 : 7, cardId: card);
        var (fight, observer) = CleaveBesideShield(source, keyword, 3, Minion(6, 5, cardId: "BG37_887"));

        Assert.Equal(bonus > 0, observer.IsAlive);
        var fish = Assert.Single(fight.Ours.Minions, m => m.CardId == "BG37_181");
        Assert.Equal((12 + bonus, 5 + bonus, false), (fish.Attack, fish.Health, fish.DivineShield));
        var djinni = fight.Ours.Minions[^1];
        Assert.Equal((9 + bonus, 9 + bonus), (djinni.Attack, djinni.Health));
    }

    [Theory]
    [InlineData(Keyword.Venomous, 1, 0)]
    [InlineData(Keyword.None, 0, 1)]
    public void Only_a_living_cookfire_can_finish_its_mission_from_the_recovered_shield(Keyword keyword, int remaining, int cards)
    {
        var cookfire = Minion(7, 7, cardId: "BG37_886") with { ScriptData1 = 1 };
        var (fight, observer) = CleaveBesideShield(cookfire, keyword);

        Assert.Equal(remaining, observer.Counter);
        Assert.Equal(cards, fight.Log.Count(line => line == "we get BG26_175"));
    }

    private static (Fight Fight, Unit Observer) CleaveBesideShield(SimMinion observer, Keyword keyword, int attack = 3, params SimMinion[] others)
    {
        // The middle shield breaks, the left observer takes damage, then the right Mecherel spends its new shield.
        var middle = Minion(0, 1, Keyword.Taunt | Keyword.DivineShield);
        var fish = Minion(12, 5, cardId: "BG37_181", tribes: Tribe.Mech | Tribe.Murloc);
        var ours = Side([observer, middle, fish, .. others]);
        var theirs = Side(Minion(attack, 2, keyword, "BG26_817"));
        Fight fight = new(ours, theirs, EffectRegistry.Default, new RandomChooser(new ScriptedRandom()), trace: true);
        var left = fight.Ours.Minions[0];
        fight.AttackNow(fight.Theirs.Minions[0]);
        return (fight, left);
    }

    [Fact]
    public void Defense_mechanism_shields_another_friendly_minion_when_attacked()
    {
        // Their 1/3 must attack the Taunt Mechanism: X gets Divine Shield first. The Mechanism's 3 kills the 1/3.
        var result = Fight(Side(Minion(3, 10, Keyword.Taunt, "BG37_182", Tribe.Mech), Minion(1, 1, cardId: "X")),
                           Side(Minion(1, 3, cardId: "A")), oursFirst: false, Effects(typeof(DefenseMechanism)));

        Assert.Equal(1, result.Outcome);
        Assert.Equal([(3, 9), (1, 1)], Stats(result.Ours));
        Assert.True(result.Ours[1].DivineShield);
        Assert.False(result.Ours[0].DivineShield);
    }

    [Fact]
    public void Defense_mechanism_gives_nothing_when_another_minion_is_attacked()
    {
        // Their 1/1000 can only attack the Taunt neighbour (shielded, so X would be the only candidate); the Mechanism (no
        // Taunt here) is never attacked, X keeps no shield.
        var ours = Side(Minion(0, 1000, Keyword.Taunt | Keyword.DivineShield, "N"), Minion(3, 10, cardId: "BG37_182", tribes: Tribe.Mech),
                        Minion(0, 5, cardId: "X"));
        var result = Fight(ours, Side(Minion(1, 1000, cardId: "A")), oursFirst: false, Effects(typeof(DefenseMechanism)));

        Assert.False(result.Ours.Single(m => m.CardId == "X").DivineShield);
    }

    [Fact]
    public void Golden_defense_mechanism_shields_two_minions_that_have_none()
    {
        // Golden: two different friendly minions; Z already has a shield, so X and Y get one without a random pick.
        var ours = Side(Minion(6, 20, Keyword.Taunt, "BG37_182", Tribe.Mech, golden: true), Minion(1, 1, cardId: "X"),
                        Minion(1, 1, Keyword.DivineShield, "Z"), Minion(1, 1, cardId: "Y"));
        var result = Fight(ours, Side(Minion(1, 6, cardId: "A")), oursFirst: false, Effects(typeof(DefenseMechanism)));

        Assert.Equal(1, result.Outcome);
        Assert.All(result.Ours.Skip(1), m => Assert.True(m.DivineShield));
    }

    [Fact]
    public void A_shield_from_defense_mechanism_is_a_gained_bonus_keyword()
    {
        // The Djinni gets the shield: +3/+4 → 9/9.
        var ours = Side(Minion(3, 10, Keyword.Taunt, "BG37_182", Tribe.Mech), Minion(6, 5, cardId: "BG37_887", tribes: Tribe.Elemental));
        var result = Fight(ours, Side(Minion(1, 3, cardId: "A")), oursFirst: false, Effects(typeof(DefenseMechanism), typeof(DriftawayDjinni)));

        Assert.Equal((9, 9), Stats(result.Ours)[1]);
    }
}
