using System.Text;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Power;
using Hearthpulse.Core.Tracking;
using static Hearthpulse.Tests.BattlegroundsReplayTests;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

public sealed class CombatCopyTests
{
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
