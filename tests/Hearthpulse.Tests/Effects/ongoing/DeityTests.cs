using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Ongoing;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Ongoing;

/// <summary>The Deities (C'Thun, Y'Shaarj, N'Zoth) awakening after X friendly Aberration deaths ("Deity (X)").</summary>
public sealed class DeityTests
{
    private const string AttackTag = "BACON_OLD_GOD_ATTACK";
    private const string HealthTag = "BACON_OLD_GOD_HEALTH";

    private static SimSide DeitySide(string deity, int attack, int health, params SimMinion[] minions) =>
        new(minions)
        {
            Extras = [deity],
            Tags = new Dictionary<string, int> { [AttackTag] = attack, [HealthTag] = health },
        };

    private static List<(int, int)> Stats(IEnumerable<SimMinion> minions) =>
        minions.Select(m => (m.Attack, m.Health)).ToList();

    [Theory]
    [InlineData(false, 48, 48)]
    [InlineData(true, 36, 36)]
    [InlineData(false, 0, 3)]
    [InlineData(true, 0, 6)]
    public void Reborn_converter_keeps_the_players_discard_bonus(bool golden, int captured, int bonus)
    {
        // 05.12 14:36 #11, events 9–13, 35–39: C'Thun goes from 249/203 to 297/251 and then to 345/299.
        // Keep it asleep here to isolate the two buffs from C'Thun's split.
        var converter = Minion(7, 5, Keyword.Reborn, "BG37_Giant_528", Tribe.Aberration, golden, CardMechanic.Deathrattle)
            with { ScriptData1 = captured, ScriptData2 = captured };
        var result = Fight(DeitySide(Tokens.CThunId, 249, 203, converter), Side(Minion(20, 100)), false);
        Assert.Equal([
            $"our Deity gets +{bonus}/+{bonus} ({249 + bonus}/{203 + bonus})",
            $"our Deity gets +{bonus}/+{bonus} ({249 + 2 * bonus}/{203 + 2 * bonus})",
        ], result.Lines("our Deity gets"));
    }

    [Fact]
    public void The_deity_objective_resolves_before_avenge_for_the_same_death()
    {
        // 09.12 08:54 #12, events 29–45. The fourth death awakens C'Thun, then a 5-Attack Merciless
        // Warden hits for 65. Use a multiple of four here to remove both random remainders.
        var ours = DeitySide(Tokens.CThunId, 240, 200,
            Minion(1, 1, Keyword.Taunt, "AB4", Tribe.Aberration),
            Minion(1, 1), Minion(2, 2), Minion(3, 3),
            Minion(5, 11, cardId: "BG37_510") with { FriendlyDeathsBeforeCapture = 3 })
            with { DeityAwakening = new DeityAwakening(3, 4) };

        var result = Fight(ours, Side(Minion(1, 66, cardId: "TARGET")), false);
        Assert.Contains(result.Log, line => line.Contains("takes 65 from our BG37_510 65/61", StringComparison.Ordinal));
        Assert.Single(result.Log, line => line.Contains(" attacks ", StringComparison.Ordinal));
    }

    [Fact]
    public void Both_deities_are_registered()
    {
        Assert.True(EffectRegistry.Default.Implements(Tokens.YShaarjId, golden: false));
        Assert.True(EffectRegistry.Default.Implements(Tokens.YShaarjId, golden: true));
        Assert.True(EffectRegistry.Default.Implements(Tokens.CThunId, golden: false));
        Assert.True(EffectRegistry.Default.Implements(Tokens.CThunId, golden: true));
        Assert.True(EffectRegistry.Default.Implements(Deity.NZothId, golden: false));
        Assert.True(Deity.IsDeity(Deity.NZothId));
    }

    [Fact]
    public void A_deity_awakens_in_the_slot_of_the_aberration_that_died_last()
    {
        // Season 15 (Power.log 2026-12-02, L573003): their 1/50 kills the four Taunt Aberrations left to right; the last one
        // died in slot 0, left of the 0/50, and Y'Shaarj takes that slot instead of the right end.
        var ours = DeitySide(
            Tokens.YShaarjId, 3, 2,
            Minion(0, 1, Keyword.Taunt, "AB1", Tribe.Aberration),
            Minion(0, 1, Keyword.Taunt, "AB2", Tribe.Aberration),
            Minion(0, 1, Keyword.Taunt, "AB3", Tribe.Aberration),
            Minion(0, 1, Keyword.Taunt, "AB4", Tribe.Aberration),
            Minion(0, 50, cardId: "N"));

        var result = Fight(ours, Side(Minion(1, 50)), oursFirst: false, Effects(typeof(YShaarj)));

        Assert.Contains("summoned our BGFYM_011 3/2 at 0", result.Log);
    }

    [Fact]
    public void Nzoth_awakens_after_its_captured_progress_and_reawakens_after_three_more_aberrations()
    {
        // N'Zoth's objective is at 1 of 3, the sleeping N'Zoth 10/12. Their 20/200 kills the two Taunt Aberrations: N'Zoth
        // awakens with Taunt in the slot of the second (0), draws the next attack and dies, back to sleep. Then the 0/50 and
        // the three other Aberrations die; after the third of them it awakens again with the same 10/12.
        var ours = DeitySide(
            Deity.NZothId, 10, 12,
            Minion(0, 1, Keyword.Taunt, "AB1", Tribe.Aberration),
            Minion(0, 1, Keyword.Taunt, "AB2", Tribe.Aberration),
            Minion(0, 50, cardId: "N"),
            Minion(0, 1, cardId: "AB3", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB4", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB5", tribes: Tribe.Aberration)) with { DeityAwakening = new DeityAwakening(1, 3) };

        var result = Fight(ours, Side(Minion(20, 200, cardId: "E")), oursFirst: false, Effects(typeof(NZoth)));

        Assert.Equal(2, result.Log.Count(l => l.EndsWith("Deity BGFYM_009 awakens", StringComparison.Ordinal)));
        Assert.Equal("summoned our BGFYM_009 10/12 Taunt at 0", result.Lines("summoned our BGFYM_009")[0]);
        Assert.Equal(2, result.Lines("summoned our BGFYM_009 10/12 Taunt").Count);
        var sleep = result.IndexOf("N'Zoth returns to sleep");
        Assert.True(sleep > 0);
        Assert.Equal(3, result.Log.Skip(sleep).TakeWhile(l => !l.EndsWith("awakens", StringComparison.Ordinal))
            .Count(l => l.StartsWith("our AB", StringComparison.Ordinal) && l.EndsWith(" dies", StringComparison.Ordinal)));
    }

    [Fact]
    public void Aberrations_that_die_together_with_nzoth_do_not_count_towards_its_return()
    {
        // Power.log 2026-12-15 12:24 (L218845, L218889, L219685): Underrot Infestor and N'Zoth die to one attack, and N'Zoth
        // comes back only after three later Aberration deaths. Here their Blade Collector hits the Taunt N'Zoth and cleaves
        // AB1 and AB2: the three die together and the two do not count. Then AB3 and AB4 die to one cleave and AB5 alone:
        // N'Zoth comes back after AB5, not after AB3.
        var nzoth = Minion(10, 12, Keyword.Taunt, Deity.NZothId, Tribe.Aberration, mechanics: CardMechanic.Deathrattle);
        var ours = DeitySide(
            Deity.NZothId, 10, 12,
            Minion(0, 1, cardId: "AB1", tribes: Tribe.Aberration),
            nzoth,
            Minion(0, 1, cardId: "AB2", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB3", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB4", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB5", tribes: Tribe.Aberration),
            Minion(0, 50, cardId: "N")) with { DeityAwakening = new DeityAwakening(0, 3) };

        var result = Fight(ours, Side(Minion(30, 500, cardId: "BG26_817")), oursFirst: false);

        // ("dies" lines come with each one's deathrattles, so AB2's is printed after N'Zoth's; the counting runs after all.)
        var log = result.Log.ToList();
        var sleep = result.IndexOf("N'Zoth returns to sleep");
        var awakens = log.FindIndex(Math.Max(0, sleep), l => l.EndsWith("Deity BGFYM_009 awakens", StringComparison.Ordinal));
        int Dies(string id) => log.FindIndex(l => l.StartsWith($"our {id} ", StringComparison.Ordinal) && l.EndsWith(" dies", StringComparison.Ordinal));
        Assert.True(sleep > 0 && awakens > sleep);
        Assert.True(Dies("AB4") > sleep && Dies("AB5") > Dies("AB4"));
        Assert.True(awakens > Dies("AB5"), "N'Zoth came back before AB5 died: AB1 or AB2 were counted");
    }

    [Fact]
    public void Nzoth_keeps_deity_buffs_but_not_damage_when_it_reawakens()
    {
        // 15.12 15:06 #4/8: Erupting Eyestalk gave the awakened N'Zoth +2/+1 twice. The player's
        // BACON_OLD_GOD_ATTACK/HEALTH rose with it (L1467521, L1467552), and the next N'Zoth kept both buffs.
        var ours = DeitySide(Deity.NZothId, 10, 12,
            Minion(0, 1, Keyword.Taunt, "AB1", Tribe.Aberration),
            Minion(0, 1, cardId: "AB2", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB3", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB4", tribes: Tribe.Aberration),
            Minion(0, 100, cardId: "BG37_050", tribes: Tribe.Aberration))
            with { DeityAwakening = new DeityAwakening(2, 3) };
        var result = Fight(ours, Side(Minion(20, 200)), false, Effects(typeof(NZoth), typeof(EruptingEyestalk)));

        var summons = result.Lines("summoned our BGFYM_009");
        Assert.Equal(2, summons.Count);
        Assert.StartsWith("summoned our BGFYM_009 10/12 Taunt", summons[0], StringComparison.Ordinal);
        Assert.StartsWith("summoned our BGFYM_009 12/13 Taunt", summons[1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_deity_on_the_captured_board_is_awake_and_gets_the_deity_buffs()
    {
        // Review m3 (a): N'Zoth awakened before the capture stands on the board; "Give your Deity +5/+5" buffs it there.
        var nzoth = Minion(10, 12, Keyword.Taunt, Deity.NZothId, Tribe.Aberration, mechanics: CardMechanic.Deathrattle);
        var ours = DeitySide(Deity.NZothId, 10, 12, Minion(0, 50, cardId: "GIVE_DEITY"), nzoth);

        var result = Fight(ours, Side(Minion(0, 50)), oursFirst: true, Effects(typeof(NZoth), typeof(GiveDeity)));

        Assert.Contains(result.Ours, m => m.CardId == Deity.NZothId && (m.Attack, m.Health) == (15, 17));
    }

    [Fact]
    public void Nzoth_that_died_at_start_of_combat_reawakens_after_three_aberrations()
    {
        // Review m3 (b), QA Q4: N'Zoth died during Start of Combat (the capture's deaths); three Aberration deaths awaken it.
        var ours = DeitySide(
            Deity.NZothId, 10, 12,
            Minion(0, 1, Keyword.Taunt, "AB1", Tribe.Aberration),
            Minion(0, 1, Keyword.Taunt, "AB2", Tribe.Aberration),
            Minion(0, 1, Keyword.Taunt, "AB3", Tribe.Aberration),
            Minion(0, 50, cardId: "N")) with
        {
            DeathsBeforeCapture = [Minion(10, 12, Keyword.Taunt, Deity.NZothId, Tribe.Aberration)],
            DeityAwakening = new DeityAwakening(0, 3),
        };

        var result = Fight(ours, Side(Minion(1, 50)), oursFirst: false, Effects(typeof(NZoth)));

        Assert.Equal("summoned our BGFYM_009 10/12 Taunt at 0", result.Lines("summoned our BGFYM_009")[0]);
    }

    [Fact]
    public void On_a_full_board_the_deity_comes_after_the_next_aberration_death_in_its_slot()
    {
        // QA Q1 (AC7): each of the four Taunt Aberrations leaves a 0/50 token in its slot, so the board is full at the fourth
        // death; the fifth Aberration's death leaves room and Y'Shaarj takes its slot (4).
        var ours = DeitySide(
            Tokens.YShaarjId, 3, 2,
            [.. Enumerable.Range(1, 4).Select(i => Minion(0, 1, Keyword.Taunt, "ABD" + i, Tribe.Aberration)),
             Minion(0, 1, Keyword.Taunt, "AB5", Tribe.Aberration), Minion(0, 50, cardId: "N1"), Minion(0, 50, cardId: "N2")]);

        var result = Fight(ours, Side(Minion(1, 50)), oursFirst: false, Effects(typeof(YShaarj), typeof(TokenDeathrattle)));

        Assert.Equal(5, result.Log.Take(result.IndexOf("summoned our BGFYM_011")).Count(l => l.StartsWith("our AB", StringComparison.Ordinal) && l.EndsWith(" dies", StringComparison.Ordinal)));
        Assert.Contains("summoned our BGFYM_011 3/2 at 4", result.Log);
    }

    [CardEffect("GIVE_DEITY")]
    private sealed class GiveDeity : CombatEffect
    {
        public override void OnFightStart(Fight fight, Unit self) => Deity.Give(fight, self.Side, 5, 5);
    }

    [CardEffect("ABD1")]
    [CardEffect("ABD2")]
    [CardEffect("ABD3")]
    [CardEffect("ABD4")]
    private sealed class TokenDeathrattle : CombatEffect
    {
        public override void Deathrattle(Fight fight, Unit self) => fight.SummonAt(self, Minion(0, 50, cardId: "TK"));
    }

    [Fact]
    public void Nzoth_without_a_captured_objective_needs_three_and_the_others_four()
    {
        static FightResult Run(string deity, Type effect) => Fight(
            DeitySide(deity, 2, 2, [.. Enumerable.Range(1, 4).Select(i => Minion(0, 1, Keyword.Taunt, "AB" + i, Tribe.Aberration)), Minion(0, 50, cardId: "N")]),
            Side(Minion(1, 50)), oursFirst: false, Effects(effect));

        int DeathsBefore(FightResult result, string deity) =>
            result.Log.Take(result.IndexOf($"Deity {deity} awakens")).Count(l => l.EndsWith(" dies", StringComparison.Ordinal));

        Assert.Equal(3, DeathsBefore(Run(Deity.NZothId, typeof(NZoth)), Deity.NZothId));
        Assert.Equal(4, DeathsBefore(Run(Tokens.CThunId, typeof(CThun)), Tokens.CThunId));
    }

    [Fact]
    public void Yshaarj_awakens_after_four_aberrations_die_with_the_players_stats()
    {
        // Four 0/1 Aberrations die to their 1/50. The sleeping Y'Shaarj has 3/2 from the player tags and is summoned
        // after the fourth death.
        var ours = DeitySide(
            Tokens.YShaarjId, 3, 2,
            Minion(0, 1, cardId: "AB1", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB2", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB3", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB4", tribes: Tribe.Aberration));

        var result = Fight(ours, Side(Minion(1, 50)), oursFirst: false, Effects(typeof(YShaarj)));

        var awaken = result.IndexOf("Deity BGFYM_011 awakens");
        Assert.True(awaken > 0);
        Assert.Equal(4, result.Log.Take(awaken).Count(l => l.EndsWith(" dies", StringComparison.Ordinal)));
        Assert.Contains(result.Log, l => l.Contains("summoned our BGFYM_011 3/2", StringComparison.Ordinal));
    }

    [Fact]
    public void Yshaarj_resummons_the_first_two_dead_aberrations()
    {
        // Two Aberrations die, then the TEST_DR_YSHAARJ minion (1/1) dies and summons Y'Shaarj. When that Y'Shaarj dies,
        // its deathrattle brings back the first two Aberrations that died this combat.
        var ours = Side(
            Minion(0, 1, cardId: "AB1", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB2", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "TEST_DR_YSHAARJ", mechanics: CardMechanic.Deathrattle));

        var result = Fight(ours, Side(Minion(1, 50)), oursFirst: false,
                           Effects(typeof(YShaarj), typeof(DrSummonYShaarj)));

        Assert.Contains(result.Log, l => l.Contains("summoned our BGFYM_011 1/1", StringComparison.Ordinal));
        Assert.Contains(result.Log, l => l.Contains("deathrattle of our BGFYM_011", StringComparison.Ordinal));
        Assert.Contains(result.Log, l => l.Contains("summoned our AB1 0/1", StringComparison.Ordinal));
        Assert.Contains(result.Log, l => l.Contains("summoned our AB2 0/1", StringComparison.Ordinal));
    }

    [Fact]
    public void Cthun_splits_its_stats_when_it_awakens()
    {
        // Their 1/1 kills the four 0/1 Aberrations. C'Thun awakens as 2/2 in the last one's slot (left of the wall) and gives
        // its stats to the only other minion: the 0/10 bystander becomes 2/12. C'Thun then kills the 1/1.
        var ours = DeitySide(
            Tokens.CThunId, 2, 2,
            Minion(0, 1, cardId: "AB1", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB2", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB3", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB4", tribes: Tribe.Aberration),
            Minion(0, 10, cardId: "WALL"));

        var result = Fight(ours, Side(Minion(1, 1)), oursFirst: false, Effects(typeof(CThun)));

        Assert.Equal(1, result.Outcome);
        // Their 1/1 gets one more attack after the awakening and takes 1 Health off C'Thun, now the left-most minion.
        Assert.Equal([(2, 1), (2, 12)], Stats(result.Ours));
    }

    [Fact]
    public void Cthun_includes_the_awakening_deaths_reborn_copy_in_the_split_once()
    {
        // 09.12 08:54 #11, events 64–75: C'Thun awakened with 652 Attack alongside three survivors.
        // The fourth recipient (Faceless Necromancer, Reborn) got the same +163, going from 5 to 168.
        var ours = DeitySide(
            Tokens.CThunId, 652, 448,
            Minion(0, 1, cardId: "AB1", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB2", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB3", tribes: Tribe.Aberration),
            Minion(0, 1, Keyword.Reborn, "BG37_512", Tribe.Aberration) with { RebornAttack = 5 },
            Minion(0, 10, cardId: "A"), Minion(0, 10, cardId: "B"), Minion(0, 10, cardId: "C"));
        var result = Fight(ours, Side(Minion(1, 1)), oursFirst: false, Effects(typeof(CThun)));

        var reborn = Assert.Single(result.Ours, m => m.CardId == "BG37_512");
        Assert.Equal((168, 113), (reborn.Attack, reborn.Health));
        Assert.All(result.Ours.Where(m => m.CardId is "A" or "B" or "C"), m => Assert.Equal((163, 122), (m.Attack, m.Health)));
    }

    [Fact]
    public void Cthun_splits_its_stats_evenly_as_in_the_real_log()
    {
        // Real log 15.11.2026 (build 255790, game 2): C'Thun awakened as 726/793 with three other minions; each got
        // +242/+264 and the remaining 1 Health went to the left-most one. Here the four 0/1 Aberrations die to their 1/1,
        // C'Thun awakens with the player's 726/793 in the slot of the last Aberration (left of the walls) and the walls get
        // +242/+265, +242/+264, +242/+264. The 1/1's next hit goes to C'Thun, now the left-most minion.
        var ours = DeitySide(
            Tokens.CThunId, 726, 793,
            Minion(0, 1, cardId: "AB1", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB2", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB3", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB4", tribes: Tribe.Aberration),
            Minion(0, 100, Keyword.DivineShield, "W1"),
            Minion(0, 100, cardId: "W2"),
            Minion(0, 100, cardId: "W3"));

        var result = Fight(ours, Side(Minion(1, 1)), oursFirst: false, Effects(typeof(CThun)));

        Assert.Equal(1, result.Outcome);
        Assert.Equal([(726, 792), (242, 365), (242, 364), (242, 364)], Stats(result.Ours));
    }

    [Fact]
    public void Cthun_gives_a_small_remainder_to_the_left_most_minions()
    {
        // 2/7 split among three: Attack 0 each + 1 to the first two, Health 2 each + 1 to the first. W1 +1/+3, W2 +1/+2,
        // W3 +0/+2. C'Thun stands left of them (the last Aberration's slot) and takes the 1/1's next hit.
        var ours = DeitySide(
            Tokens.CThunId, 2, 7,
            Minion(0, 1, cardId: "AB1", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB2", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB3", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB4", tribes: Tribe.Aberration),
            Minion(0, 100, Keyword.DivineShield, "W1"),
            Minion(0, 100, cardId: "W2"),
            Minion(0, 100, cardId: "W3"));

        var result = Fight(ours, Side(Minion(1, 1)), oursFirst: false, Effects(typeof(CThun)));

        Assert.Equal(1, result.Outcome);
        Assert.Equal([(2, 6), (1, 103), (1, 102), (0, 102)], Stats(result.Ours));
    }

    [Fact]
    public void Cthun_gives_the_remainder_to_random_minions()
    {
        // The same 2/7 over three, but the leftover points go where the picks say, as in Power.log 2026-12-15 12:24 game 4
        // fight 9 (the +1 Attack to the middle minion, the +1 Health to the right-most). Picks: four 0s for their 1/1's
        // attacks on the Aberrations; Attack point 1 = pick 2 of [W1, W2, W3] (W3), point 2 = pick 1 of [W1, W2] (W2);
        // the Health point = pick 2 of [W1, W2, W3] (W3). W1 +0/+2, W2 +1/+2, W3 +1/+3.
        var ours = DeitySide(
            Tokens.CThunId, 2, 7,
            Minion(0, 1, cardId: "AB1", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB2", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB3", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB4", tribes: Tribe.Aberration),
            Minion(0, 100, Keyword.DivineShield, "W1"),
            Minion(0, 100, cardId: "W2"),
            Minion(0, 100, cardId: "W3"));

        var result = Fight(ours, Side(Minion(1, 1)), oursFirst: false, Effects(typeof(CThun)), 0, 0, 0, 0, 2, 1, 2);

        Assert.Equal(1, result.Outcome);
        Assert.Equal([(2, 6), (0, 102), (1, 102), (1, 103)], Stats(result.Ours));
    }

    [Fact]
    public void Cthun_splits_after_whenever_you_summon_triggers()
    {
        // Power.log 2026-12-15 12:24 game 2 fight 7: Erupting Eyestalk ("Whenever you summon an Aberration, give this and
        // your Deity +2/+1") reacts to the new C'Thun first, then C'Thun splits its bigger stats. C'Thun 2/2 awakens, the
        // Eyestalk 0/100 gets +2/+1 and C'Thun +2/+1 (4/3); the split gives the Eyestalk +4/+3: 6/104. Splitting first would
        // give it +2/+2, then +2/+1: 4/103. C'Thun (left-most) then kills their 1/1 and keeps 4/2.
        var ours = DeitySide(
            Tokens.CThunId, 2, 2,
            Minion(0, 1, cardId: "AB1", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB2", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB3", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB4", tribes: Tribe.Aberration),
            Minion(0, 100, cardId: "BG37_050", tribes: Tribe.Aberration));

        var result = Fight(ours, Side(Minion(1, 1)), oursFirst: false, Effects(typeof(CThun), typeof(EruptingEyestalk)));

        Assert.Equal(1, result.Outcome);
        Assert.Equal((6, 104), Stats(result.Ours)[^1]);
        Assert.Equal(4, result.Ours.First().Attack);
    }

    [Fact]
    public void Reported_aberration_board_with_yshaarj_is_not_a_certain_loss()
    {
        // The exact turn-3 board from the reported game: three Aberrations vs a 9/7 and a 3/3. Underrot Spawn's token is
        // the fourth Aberration death, so Y'Shaarj awakens with the player's 3/2. The old simulator ignored the Deity
        // extra and reported a certain loss; this board must keep a real chance to win.
        var ours = new SimSide(
        [
            Minion(3, 2, cardId: "BG36_098", tribes: Tribe.Aberration) with { EntityId = 1084 },
            Minion(2, 3, cardId: "BG36_110", tribes: Tribe.Aberration),
            Minion(2, 2, cardId: "BG36_116", tribes: Tribe.Aberration, mechanics: CardMechanic.Deathrattle) with { ScriptData1 = 1 },
        ])
        {
            Extras = [Tokens.YShaarjId],
            Tags = new Dictionary<string, int> { [AttackTag] = 3, [HealthTag] = 2 },
        };
        var theirs = new SimSide(
        [
            Minion(9, 7, cardId: "BG26_174"),
            Minion(3, 3, cardId: "BG36_345"),
        ]);

        var odds = CombatSimulator.Run(ours, theirs, firstAttackerIsOurs: true,
                                       new SimOptions { Runs = 20_000, FirstAttackerEntityId = 1084 });

        Assert.True(odds.Win > 0);
        Assert.True(odds.Loss < 1);
        Assert.Equal(0, odds.Unsimulated);
    }

    [Fact]
    public void Drifting_sacrifice_buffs_the_sleeping_deity_twice_through_reborn()
    {
        // Drifting Sacrifice dies, gives +2/+1, comes back with Reborn and dies again for another +2/+1. The two other
        // Aberration deaths are the third and fourth, so Y'Shaarj awakens at 5/3.
        var ours = DeitySide(
            Tokens.YShaarjId, 1, 1,
            Minion(1, 1, Keyword.Reborn, "BG36_113", Tribe.Aberration, mechanics: CardMechanic.Deathrattle),
            Minion(0, 1, cardId: "AB1", tribes: Tribe.Aberration),
            Minion(0, 1, cardId: "AB2", tribes: Tribe.Aberration));

        var result = Fight(ours, Side(Minion(1, 50)), oursFirst: false,
                           Effects(typeof(YShaarj), typeof(DriftingSacrifice)));

        Assert.Contains(result.Log, l => l.Contains("our Deity gets +2/+1 (3/2)", StringComparison.Ordinal));
        Assert.Contains(result.Log, l => l.Contains("our Deity gets +2/+1 (5/3)", StringComparison.Ordinal));
        Assert.Contains(result.Log, l => l.Contains("summoned our BGFYM_011 5/3", StringComparison.Ordinal));
    }

    [Fact]
    public void Faceless_converter_uses_its_captured_script_values()
    {
        // Printed +2/+1, but the captured text variables are +5/+3 (improved by Tavern spells).
        var ours = DeitySide(
            Tokens.YShaarjId, 1, 1,
            Minion(2, 2, cardId: "BG36_318", tribes: Tribe.Aberration, mechanics: CardMechanic.Deathrattle) with
            {
                ScriptData1 = 5,
                ScriptData2 = 3,
            });

        var result = Fight(ours, Side(Minion(1, 50)), oursFirst: false,
                           Effects(typeof(YShaarj), typeof(FacelessConverter)));

        Assert.Contains(result.Log, l => l.Contains("our Deity gets +5/+3 (6/4)", StringComparison.Ordinal));
    }

    [Fact]
    public void Cthrax_wrecker_buffs_the_deity_when_it_attacks_and_when_it_dies()
    {
        var ours = DeitySide(
            Tokens.YShaarjId, 1, 1,
            Minion(4, 4, cardId: "BGDUO_701", mechanics: CardMechanic.Deathrattle));

        var result = Fight(ours, Side(Minion(1, 50)), oursFirst: true,
                           Effects(typeof(YShaarj), typeof(CThraxWrecker)));

        Assert.Contains(result.Log, l => l.Contains("our Deity gets +4/+4 (5/5)", StringComparison.Ordinal));
        Assert.Contains(result.Log, l => l.Contains("our Deity gets +4/+4 (9/9)", StringComparison.Ordinal));
    }

    [Fact]
    public void Unregistered_deity_extra_is_marked_approximate()
    {
        // The old registration gap: an extra with no effect used to be ignored without making the odds approximate.
        var ours = new SimSide([Minion(1, 1)]) { Extras = [Tokens.YShaarjId] };
        var odds = CombatSimulator.Run(ours, Side(Minion(1, 1)), firstAttackerIsOurs: null,
                                       new SimOptions { Runs = 100, Effects = EffectRegistry.Empty });

        Assert.True(odds.Approximate);
        Assert.True(odds.Unsimulated >= 1);
    }
}
