using System.Text;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Secrets;
using Hearthpulse.Core.Battlegrounds.Effects.Timewarped;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Tracking;
using static Hearthpulse.Tests.BattlegroundsReplayTests;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

public sealed class CombatCopyTests
{
    [Theory]
    [InlineData(0, 3)]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    public void A_shield_partly_spent_before_capture_has_only_its_remaining_hits(int spent, int remaining)
    {
        var capture = Capture("[]", Tag(101, "DIVINE_SHIELD", 3), Tag(101, "DIVINE_SHIELD_DAMAGE", spent));
        var minion = Assert.Single(capture.Ours.Minions);
        Assert.Equal(remaining, minion.ShieldHits);
        Fight fight = new(capture.Ours, Side(), EffectRegistry.Default, new RandomChooser(new ScriptedRandom()), trace: true);
        var unit = Assert.Single(fight.Ours.Minions);
        for (var hit = 0; hit < remaining; hit++) Assert.Equal(0, fight.DealDamage(null, unit, 1));
        Assert.Equal(1, fight.DealDamage(null, unit, 1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_unknown_creation_part_uses_its_visible_battlecry_tag_with_rylak(bool shown)
    {
        var capture = Capture("""
            [{"id":"BG26_RLK_824","type":"MINION","attack":1,"health":2,"races":["UNDEAD"]},
             {"id":"BG37_Giant_300","type":"MINION","attack":1,"health":2,"mechanics":["DEATHRATTLE"]}]
            """,
            [.. Entity(120, "BG26_RLK_824", Me, "PLAY", "MINION", "ATK=3", "HEALTH=4", "ZONE_POSITION=2",
                "MODULAR_ENTITY_PART_1=999999", "MODULAR_ENTITY_PART_2=99118", "BACON_PUTRICIDES_CREATION_TOOLTIP=1", $"BATTLECRY={(shown ? 1 : 0)}"),
            .. Entity(121, "BG37_Giant_300", Me, "PLAY", "MINION", "ATK=1", "HEALTH=2", "ZONE_POSITION=3", "DEATHRATTLE=1")]);
        var creation = Assert.Single(capture.Ours.Minions, m => m.EntityId == 120);
        Assert.Equal(999999, creation.CreationPart);
        var items = CombatSimulator.Explain(capture.Ours, false).Where(m => m.CardId == creation.CardId);
        if (shown) Assert.Equal(UnsimulatedReason.MissingEffect, Assert.Single(items).Reason);
        else Assert.Empty(items);
        Assert.Empty(CombatSimulator.Explain(Side(creation), false));
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 0)]
    [InlineData(false, 3)]
    [InlineData(true, 3)]
    public void Restoring_the_original_shield_restores_its_count_too(bool secret, int captured)
    {
        var mech = Minion(1, 3, captured > 0 ? Keyword.DivineShield : Keyword.None, "MECH", Tribe.Mech) with { ShieldHits = captured };
        var ours = secret ? Side(mech) with { Secrets = [Redemption.BetterId] } : Side(mech) with { Extras = ["BG30_MagicItem_440"] };
        Fight fight = new(ours, Side(), EffectRegistry.Default, new RandomChooser(new ScriptedRandom()), trace: true);
        var unit = Assert.Single(fight.Ours.Minions);
        if (captured > 0) fight.DealDamage(null, unit, 1);
        else fight.GiveKeywords(unit, Keyword.DivineShield);
        Assert.Equal(captured == 0 ? 1 : 2, unit.ShieldHits);

        fight.Destroy(unit);
        fight.ResolveDeaths();
        var copy = Assert.Single(fight.Ours.Minions);
        Assert.Equal(captured, copy.ShieldHits);
        for (var hit = 0; hit < captured; hit++) Assert.Equal(0, fight.DealDamage(null, copy, 1));
        Assert.Equal(1, fight.DealDamage(null, copy, 1));
    }

    [Fact]
    public void A_hag_restores_the_original_shield_count_with_the_enchantments()
    {
        var minion = Minion(1, 3, Keyword.Reborn | Keyword.DivineShield, "U", Tribe.Undead) with { ShieldHits = 3 };
        Fight fight = new(Side(Minion(3, 3, cardId: "BG34_Giant_342"), minion), Side(),
            EffectRegistry.Default, new RandomChooser(new ScriptedRandom()), trace: true);
        new TimewarpedHag().OnFightStart(fight, fight.Ours.Minions[0]);
        var unit = fight.Ours.Minions[1];
        fight.DealDamage(null, unit, 1);
        fight.Destroy(unit);
        fight.ResolveDeaths();
        var copy = fight.Ours.Minions[1];
        Assert.False(copy.Reborn);
        Assert.Equal(3, copy.ShieldHits);
    }

    [Theory]
    [InlineData("BG25_001", true)]
    [InlineData("OTHER", false)]
    public void A_plain_copy_after_rebirth_restores_only_printed_reborn(string id, bool printed)
    {
        var original = Minion(2, 1, printed ? Keyword.Reborn | Keyword.Taunt : Keyword.Taunt, id) with { Reborn = true };
        var reborn = original.RebornCopy();
        Assert.False(reborn.Reborn);
        Assert.Equal(printed, reborn.PlainCopy().Reborn);
        Assert.Equal(original.BaseKeywords, reborn.BaseKeywords);
    }

    [Fact]
    public void Kangor_returns_hardlight_with_its_printed_shield_even_without_a_mechanics_entry()
    {
        var capture = Capture("""
            [{"id":"BG37_176","type":"MINION","attack":7,"health":7,"races":["MECHANICAL"],
              "text":"<b>Divine Shield</b>. After a friendly <b>Divine Shield</b> prevents damage, gain that much Attack."}]
            """,
            [
                .. Entity(120, "BG37_176", Me, "PLAY", "MINION", "ATK=29", "HEALTH=16", "ZONE_POSITION=2"),
                Tag(120, "ZONE", "GRAVEYARD"),
            ]);
        var ours = Side(Minion(1, 1, cardId: "BGS_012")) with { DeathsBeforeCapture = capture.Ours.DeathsBeforeCapture };
        var result = SimTestKit.Fight(ours, Side(Minion(1, 1)));
        var copy = Assert.Single(result.Ours);
        Assert.Equal(("BG37_176", 7, 7, true), (copy.CardId, copy.Attack, copy.Health, copy.DivineShield));
    }

    [Theory]
    [InlineData(false, CardMechanic.None)]
    [InlineData(true, CardMechanic.Deathrattle)]
    public void Reborn_loses_granted_mechanics_but_keeps_printed_ones(bool printed, CardMechanic expected)
    {
        // 14.12 22:05 #2/9 and #2/10. Scaretaker has Unholy Ritual before its first death.
        // When the Reborn copy dies the two Shackled Shades do not give the army another +6 Attack.
        var mechanics = printed ? """["DEATHRATTLE"]""" : "[]";
        var fight = Capture($$"""
            [{"id":"BG26_801","type":"MINION","attack":4,"health":6,"mechanics":{{mechanics}}}]
            """, Tag(101, "REBORN", 1), Tag(101, "DEATHRATTLE", 1), Tag(101, "BACON_RALLY", 1));
        var minion = Assert.Single(fight.Ours.Minions);
        Assert.Equal(CardMechanic.Deathrattle | CardMechanic.Rally, minion.Mechanics);
        Assert.Equal(expected, minion.RebornCopy().Mechanics);
    }

    [Fact]
    public void Kangors_plain_copy_keeps_both_halves_of_a_creation_that_died_before_the_first_attack()
    {
        var capture = Capture("""
            [{"id":"BG_GIL_681","dbfId":96780,"type":"MINION","attack":3,"health":4,"techLevel":2,"races":["ALL"]},
             {"id":"BG_ULD_275","dbfId":99524,"type":"MINION","attack":2,"health":5,"techLevel":3,"races":["UNDEAD"],
              "mechanics":["TAUNT","REBORN"]}]
            """,
            [
                .. Entity(120, "BG_GIL_681", Me, "PLAY", "MINION", "ATK=29", "HEALTH=16", "ZONE_POSITION=2",
                    "BACON_PUTRICIDES_CREATION_TOOLTIP=1", "MODULAR_ENTITY_PART_1=99524", "MODULAR_ENTITY_PART_2=96780"),
                Tag(120, "ZONE", "GRAVEYARD"),
            ]);
        var plain = Assert.Single(capture.Ours.DeathsBeforeCapture).PlainCopy();
        Assert.True((plain.Tribes & Tribe.Mech) != 0);
        Assert.Equal((5, 9, 3, 99524), (plain.Attack, plain.Health, plain.TechLevel, plain.CreationPart));
        Assert.Equal(Keyword.Taunt | Keyword.Reborn, plain.Keywords);
    }

    [Fact]
    public void A_captured_creation_uses_both_printed_halves_only_once_when_reborn()
    {
        // A 4/2 primary with Rally and Bone Wraith (2/5, Taunt and Reborn). The visible stats include both halves.
        var capture = Capture("""
            [{"id":"BG26_801","dbfId":122481,"type":"MINION","attack":4,"health":2,"techLevel":4,"mechanics":["BACON_RALLY"]},
             {"id":"BG_ULD_275","dbfId":99524,"type":"MINION","attack":2,"health":5,"techLevel":3,"races":["UNDEAD"],
              "mechanics":["TAUNT","REBORN"]}]
            """, Tag(101, "MODULAR_ENTITY_PART_1", 99524), Tag(101, "MODULAR_ENTITY_PART_2", 122481),
            Tag(101, "BACON_PUTRICIDES_CREATION_TOOLTIP", 1), Tag(101, "ATK", 35), Tag(101, "HEALTH", 27),
            Tag(101, "TAUNT", 1), Tag(101, "REBORN", 1));
        var minion = Assert.Single(capture.Ours.Minions);
        Assert.Equal((35, 27, 99524), (minion.Attack, minion.Health, minion.CreationPart));
        var reborn = minion.RebornCopy();
        Assert.Equal((6, 1, 7, Keyword.Taunt, 99524), (reborn.Attack, reborn.Health, reborn.MaxHealth, reborn.Keywords, reborn.CreationPart));
        Assert.Equal(CardMechanic.Rally, reborn.Mechanics);
        var plain = minion.PlainCopy();
        Assert.Equal((6, 7, Tribe.Undead, Keyword.Taunt | Keyword.Reborn), (plain.Attack, plain.Health, plain.Tribes, plain.Keywords));
    }

    [Fact]
    public void Kangor_counts_mechs_that_died_before_the_first_attack_and_restores_printed_stats()
    {
        // 14.12 22:05 #4/11. Rapid Reanimation destroyed the first Mech before capture.
        // A buffed Mech with a spent shield should return at its printed size with Divine Shield.
        var capture = Capture("""
            [{"id":"OLD_MECH","type":"MINION","attack":2,"health":3,"races":["MECHANICAL"],
              "techLevel":2,"mechanics":["DIVINE_SHIELD"]}]
            """,
            [
                .. Entity(120, "OLD_MECH", Me, "PLAY", "MINION", "ATK=29", "HEALTH=16", "ZONE_POSITION=2"),
                Tag(120, "ZONE", "GRAVEYARD"),
            ]);
        var mech = Assert.Single(capture.Ours.DeathsBeforeCapture);
        Assert.Equal(Tribe.Mech, mech.Tribes);
        var ours = Side(Minion(1, 1, cardId: "NEW_MECH", tribes: Tribe.Mech), Minion(1, 1, cardId: "BGS_012")) with
        {
            DeathsBeforeCapture = [Minion(1, 1), mech],
        };
        var result = SimTestKit.Fight(ours, Side(Minion(1, 2)));
        Assert.Equal(["OLD_MECH", "NEW_MECH"], result.Ours.Select(m => m.CardId));
        var first = result.Ours[0];
        Assert.Equal((2, 3, true), (first.Attack, first.Health, first.DivineShield));
    }

    private static BattlegroundsTracker.CombatCapture Capture(string cards, params string[] beforeAttack)
    {
        using var json = new MemoryStream(Encoding.UTF8.GetBytes(cards));
        string[] lines =
        [
            .. Setup, Tag(51, "ZONE", "REMOVEDFROMGAME"), .. CombatSetup(), .. beforeAttack,
            .. BattlegroundsReplayTests.Fight(win: true),
        ];
        var tracker = new BattlegroundsTracker { Cards = CardDb.Parse("enUS", json) };
        tracker.SimOptions = tracker.SimOptions with { Runs = 1, MinRuns = 0 };
        var parser = new PowerParser(new DateOnly(2026, 12, 14));
        parser.AddListener(tracker);
        foreach (var line in lines)
        {
            parser.Feed("D 12:30:00.0000000 GameState." + line);
        }

        parser.Flush();
        return Assert.Single(tracker.Captures).Capture;
    }
}
