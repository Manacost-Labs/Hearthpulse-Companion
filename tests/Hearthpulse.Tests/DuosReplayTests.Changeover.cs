using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Replay;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

/// <summary>Between combatants the controller can change before either fighter signal.</summary>
public sealed partial class DuosReplayTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_partner_hand_does_not_follow_the_controller_during_our_leg(bool revealFirst)
    {
        var recorder = Run([.. HdtSetup(), Game("TURN", 2),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(92, revealFirst ? "BG25_011" : "", Partner, "HAND", "MINION"),
            Tag(92, "CONTROLLER", Me),
            .. revealFirst ? Array.Empty<string>() : new[] { "DebugPrintPower() - CHANGE_ENTITY - Updating Entity=92 CardID=BG25_011" },
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            Game("TURN", 3), Tag(92, "ZONE_POSITION", 2),
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.DoesNotContain(" BG25_011 ", shared, StringComparison.Ordinal);
        Assert.DoesNotContain(recorder.Events, e => e.Contains(" BG25_011 ", StringComparison.Ordinal));
    }

    [Fact]
    public void The_trinket_slot_can_switch_owners_before_the_partner_is_announced()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(122, "BG30_Trinket_1st", Me, "PLAY", "BATTLEGROUND_TRINKET"),
            Game("TURN", 2), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            Tag(122, "CONTROLLER", Partner), Tag(122, "CONTROLLER", Me),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner), Game("TURN", 3),
            "DebugPrintPower() - CHANGE_ENTITY - Updating Entity=122 CardID=BG30_MagicItem_888",
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.DoesNotContain(" BG30_MagicItem_888 ", shared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_attack_on_our_active_combat_copy_with_no_damage_is_a_loss(bool proposed)
    {
        var (_, recorder, tracker) = Play([.. HdtSetup(), .. CombatSetup(), Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4),
            Tag(10, "ZONE", "SETASIDE"),
            .. Entity(121, "TB_BaconShop_HERO_50", Me, "PLAY", "HERO", "PLAYER_ID=1", "HEALTH=30"),
            Player("HERO_ENTITY", 121), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            Start("ATTACK", 110), proposed ? Game("PROPOSED_DEFENDER", 121) : Tag(121, "DEFENDING", 1), End,
            Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3)]);
        Assert.Contains("f LOSS 0 0", recorder.Events);
        var match = Assert.Single(tracker.Combats);
        Assert.Equal(("Loss", 0), (match.Result, match.DamageTaken));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_visible_minion_can_turn_golden_before_the_first_fighter_signal(bool confirmed)
    {
        var recorder = Run([.. HdtSetup(), .. CombatSetup(),
            "DebugPrintPower() - CHANGE_ENTITY - Updating Entity=101 CardID=BG26_801_G",
            .. confirmed ? new[] { Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me) } : Array.Empty<string>(),
            Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), Tag(111, "DAMAGE", 8), End, Game("TURN", 3),
        ]);
        var events = recorder.Events;
        var id = IdOf(events, "BG26_801_G");
        Assert.Contains(events, line => line.StartsWith($"E {id} L PLAY ", StringComparison.Ordinal));
        Assert.Contains(events, line => line.StartsWith($"M ATTACK {id} ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, 5)]
    [InlineData(false, 0)]
    public void The_active_portrait_can_get_its_team_after_the_handoff(bool ours, int damage)
    {
        var (_, recorder, tracker) = Play([.. HdtSetup(), .. CombatSetup(), Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            .. Entity(121, "TB_BaconShop_HERO_08", Me, "PLAY", "HERO", "HEALTH=30", "PLAYER_ID=5"),
            Player("HERO_ENTITY", 121), Tag(121, "BACON_DUO_TEAM_ID", ours ? 1 : 2),
            Start("ATTACK", 121), Tag(110, "DAMAGE", 5), End, Game("TURN", 3)]);
        Assert.Equal(damage, Assert.Single(tracker.Combats).DamageDealt);
        Assert.Contains(ours ? "f WIN 0 5" : "f TIE 0 0", recorder.Events);
    }

    [Theory]
    [InlineData(Me, 'L')]
    [InlineData(Partner, 'P')]
    public void A_summon_and_its_death_can_precede_the_fighter_signal(int first, char side)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner), .. CombatSetup(),
            Start("TRIGGER", 101),
            .. Entity(123, "BG32_330", Me, "PLAY", "MINION", "ATK=2", "HEALTH=1", "ZONE_POSITION=2"),
            End, Start("DEATHS", 1), Tag(123, "ZONE", "GRAVEYARD"), End,
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", first),
            Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3),
        ]);
        var events = recorder.Events.ToList();
        var id = IdOf(events, "BG32_330");
        var summoned = events.FindIndex(line => line.StartsWith($"E {id} {side} PLAY ", StringComparison.Ordinal));
        var died = events.IndexOf($"Y {id}");
        Assert.True(summoned > 0 && died > summoned);
        Assert.Contains("M DEATHS -", events.Skip(summoned).Take(died - summoned));
        Assert.DoesNotContain(events, e => e.Contains(" HAND ", StringComparison.Ordinal) && e.Contains(" BG32_330 ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_card_held_by_a_separate_teammate_cannot_enter_our_hand_during_an_attack()
    {
        var recorder = Run([.. DuosSetup(), .. CombatSetup(), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            .. Entity(92, "BG25_011", Partner, "HAND", "MINION"), Tag(92, "CONTROLLER", Me),
            Start("ATTACK", 101), Game("PROPOSED_DEFENDER", 111), Tag(111, "DAMAGE", 4), End,
            Tag(92, "CONTROLLER", Partner), Game("TURN", 3),
        ]);
        var shared = ReplayUpload.Prepare(recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData()), CardDb.Empty);
        Assert.NotNull(shared);
        Assert.DoesNotContain(" BG25_011 ", shared, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "HAND")]
    [InlineData(false, "HAND")]
    [InlineData(true, "SETASIDE")]
    [InlineData(false, "SETASIDE")]
    public void A_preexisting_private_card_cannot_be_reassigned_by_a_combat_controller_change(bool separate, string parked)
    {
        var recorder = Run([.. separate ? DuosSetup() : HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(125, "BG25_011", Partner, "HAND", "MINION"),
            Tag(125, "ZONE", parked), .. CombatSetup(), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            Tag(125, "CONTROLLER", Me), Tag(125, "ZONE", "HAND"), Tag(125, "ZONE_POSITION", 2),
            Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3), Tag(125, "ZONE_POSITION", 1),
        ]);
        Assert.DoesNotContain(recorder.Events, e => e.Contains(" BG25_011 ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Me, 'L')]
    [InlineData(Partner, 'P')]
    public void A_public_summon_does_not_make_its_previous_or_next_hand_public(int fighter, char side)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner), .. CombatSetup(),
            .. Entity(123, "BG32_330", Me, "HAND", "MINION", "ZONE_POSITION=2"),
            Start("TRIGGER", 101), Tag(123, "ZONE", "PLAY"), End,
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", fighter),
            Start("TRIGGER", 101), Tag(123, "ZONE", "HAND"), End,
            Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3), Tag(123, "ZONE_POSITION", 1),
        ]);
        var events = recorder.Events;
        Assert.Contains(events, e => e.Contains($" {side} PLAY 2 BG32_330 ", StringComparison.Ordinal));
        Assert.DoesNotContain(events, e => e.Contains(" HAND ", StringComparison.Ordinal) && e.Contains(" BG32_330 ", StringComparison.Ordinal));
    }
}
