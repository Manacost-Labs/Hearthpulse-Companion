using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Battlegrounds.Effects.Player;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim.Player;

/// <summary>
/// Rapid Reanimation (BG25_HERO_103p): "Choose a friendly minion. Start of Combat: Destroy it. When you have space,
/// resummon an exact copy." The destroy happened before the capture; the capture remembers the destroyed minion by the hero
/// power's id. Expected results are worked out by hand in each comment.
/// </summary>
public sealed class RapidReanimationTests
{
    private const string Power = "BG25_HERO_103p";

    private static SimSide Teron(SimSide side, params SimMinion[] removed) => side with
    {
        Extras = [Power],
        RemovedByExtras = new Dictionary<string, IReadOnlyList<SimMinion>> { [Power] = removed },
    };

    private static SimMinion[] FullBoard(SimMinion? last = null) =>
        Enumerable.Range(0, 6).Select(i => Minion(1, 1, cardId: $"M{i}")).Append(last ?? Minion(1, 1, cardId: "M6")).ToArray();

    [Fact]
    public void On_a_full_board_the_exact_copy_comes_after_the_first_death_at_the_right_end()
    {
        // Seven 1/1s (the deathrattle summons refilled the board at Start of Combat), the destroyed minion was a buffed
        // 9/8 Taunt. M0 attacks their 1/100 and dies: room at last, the 9/8 Taunt copy appears at slot 6, once.
        var ours = Teron(Side(FullBoard()), Minion(2, 2, Keyword.Taunt, "COPY") with { Attack = 9, Health = 8, MaxHealth = 8 });
        var result = Fight(ours, Side(Minion(1, 100, cardId: "WALL")), oursFirst: true, Effects(typeof(RapidReanimation)));

        Assert.Equal("summoned our COPY 9/8 Taunt at 6", Assert.Single(result.Lines("summoned our ")));
        Assert.True(result.IndexOf("our M0 1/0 dies") < result.IndexOf("summoned our COPY"), string.Join('\n', result.Log));
        Assert.Contains("our Rapid Reanimation resummons COPY", result.Log);
    }

    [Fact]
    public void The_next_swing_keeps_its_target_then_windfury_must_hit_the_new_taunt()
    {
        // 14.12 22:05 #2/13 and 07.12 23:29 #11. The only Taunt is the late copy on the side
        // that just attacked. The next attack hits a previous defender, the one after it sees the Taunt.
        var ours = Teron(Side(FullBoard()), Minion(2, 8, Keyword.Taunt, "COPY"));
        var result = Fight(ours, Side(Minion(1, 100, Keyword.Windfury, "WALL")), true, Effects(typeof(RapidReanimation)));

        Assert.Equal("their WALL 1/99 Windfury attacks our M1 1/1", result.Lines("their WALL").First(l => l.Contains(" attacks ")));
        Assert.Contains("their WALL 1/98 Windfury attacks our COPY 2/8 Taunt", result.Log);
    }

    [Fact]
    public void A_late_copy_can_still_be_the_only_remaining_target()
    {
        var ours = Teron(Side(FullBoard()), Minion(2, 8, Keyword.Taunt, "COPY"));
        var result = Fight(ours, Side(Minion(1, 100, cardId: "WALL")), true, Effects(typeof(RapidReanimation), typeof(ClearBoard)));
        Assert.Contains("their WALL 1/99 attacks our COPY 2/8 Taunt", result.Log);
    }

    [CardEffect("M0")]
    private sealed class ClearBoard : CombatEffect
    {
        public override void Deathrattle(Fight fight, Unit self)
        {
            foreach (var friend in fight.Alive(self.Side)) fight.Destroy(friend, self);
        }
    }

    [Fact]
    public void The_exact_copy_of_a_beast_does_not_get_the_beast_bonus_it_already_shows()
    {
        // Review m1: the player's Beasts have +21/+17 this game (BG34_Giant_362pe, as at L503742); the destroyed Beast 30/30
        // showed it already, so its exact copy is 30/30, not 51/47. A Beast summoned fresh would get the bonus.
        var beast = Minion(9, 13, cardId: "COPY", tribes: Tribe.Beast) with { Attack = 30, Health = 30, MaxHealth = 30 };
        var ours = Teron(Side(FullBoard()), beast) with
        {
            PlayerEnchantments = [new SimEnchantment(SimInputs.BeastArmyPlayerEnchantment) { ScriptData1 = 21, ScriptData2 = 17 }],
        };

        var result = Fight(ours, Side(Minion(1, 100, cardId: "WALL")), oursFirst: true, Effects(typeof(RapidReanimation)));

        Assert.Equal("summoned our COPY 30/30 at 6", Assert.Single(result.Lines("summoned our ")));
    }

    [Fact]
    public void The_exact_copy_comes_one_slot_right_of_the_one_the_destroyed_minion_stood_in()
    {
        // Power.log 2026-12-14 22:05: Caretaker #19851 stood in slot 2 (L626696), its copy #20276 came to slot 3 (L632219).
        // Here the destroyed minion stood in slot 2; M0 dies, the board is M1..M6 and the copy goes to index 2 (slot 3).
        var ours = Teron(Side(FullBoard()), Minion(9, 8, cardId: "COPY") with { RemovedFromSlot = 2 });

        var result = Fight(ours, Side(Minion(1, 100, cardId: "WALL")), oursFirst: true, Effects(typeof(RapidReanimation)));

        Assert.Equal("summoned our COPY 9/8 at 2", Assert.Single(result.Lines("summoned our ")));
    }

    [Fact]
    public void The_exact_copy_gets_the_undead_army_raised_after_it_left_the_board()
    {
        // Power.log 2026-12-14 22:05 (#2/10): the copy of Timewarped Caretaker comes back with 7 Attack plus the Undead Army
        // of now (28): 35. The destroyed Caretaker left with Undead Army 19 in its 26 Attack, so the copy gets 28 - 19 = +9.
        var caretaker = Minion(7, 10, cardId: "COPY", tribes: Tribe.Undead) with
        {
            Attack = 26,
            EnchantmentValues = [new SimEnchantment(SimInputs.UndeadArmyEnchantment) { Attack = 19 }],
        };
        var ours = Teron(Side(FullBoard()), caretaker) with
        {
            PlayerEnchantments = [new SimEnchantment(SimInputs.UndeadArmyPlayerEnchantment) { Attack = 28 }],
        };

        var result = Fight(ours, Side(Minion(1, 100, cardId: "WALL")), oursFirst: true, Effects(typeof(RapidReanimation)));

        Assert.Equal("summoned our COPY 35/10 at 6", Assert.Single(result.Lines("summoned our ")));
    }

    [Fact]
    public void Reanimation_waits_for_both_windfury_swings_even_when_the_second_kills_nobody()
    {
        // 15.12 15:06 #4/13: a Taunt copy with room after the first hit appears only after the second.
        // Here the second target survives, so waiting until the next death phase would also be too late.
        var ours = Teron(Side([Minion(1, 1, Keyword.Taunt, "FIRST"), Minion(0, 20, cardId: "SECOND"), .. FullBoard().Skip(2)]),
            Minion(9, 8, Keyword.Taunt, "COPY"));
        var result = Fight(ours, Side(Minion(5, 20, Keyword.Windfury, "WIND")), false, Effects(typeof(RapidReanimation)));

        var second = result.IndexOf("WIND 5/19 Windfury attacks our SECOND");
        var summoned = result.IndexOf("summoned our COPY");
        Assert.True(second >= 0 && summoned > second, string.Join('\n', result.Log));
        Assert.True(summoned < result.IndexOf("our M2 1/1 attacks"), string.Join('\n', result.Log));
        Assert.Single(result.Lines("summoned our COPY"));
    }

    [Fact]
    public void A_reborn_copy_takes_the_room_first_and_the_copy_comes_after_the_next_death_phase()
    {
        // Decision R7: the owed copy comes at the end of a death phase that leaves room, after its Reborn copies. M0 (Reborn)
        // dies first and its copy fills the board again; when that copy dies too, the 9/8 comes.
        var ours = Teron(Side([Minion(1, 1, Keyword.Reborn, "R"), .. FullBoard().Skip(1)]), Minion(9, 8, cardId: "COPY"));

        var result = Fight(ours, Side(Minion(1, 100, cardId: "WALL")), oursFirst: true, Effects(typeof(RapidReanimation)));

        var reborn = result.IndexOf("reborn our R");
        Assert.True(reborn >= 0 && result.IndexOf("summoned our COPY") > result.IndexOf("our R 1/0 dies"), string.Join('\n', result.Log));
        Assert.Single(result.Lines("summoned our "));
    }

    [Fact]
    public void Nothing_is_owed_when_the_copy_is_already_on_the_board_or_there_was_space()
    {
        // With space at Start of Combat the copy came back before the capture (CREATOR = the hero power).
        var withCopy = Teron(Side(FullBoard(Minion(9, 8, cardId: "COPY") with { CreatorCardId = Power })), Minion(9, 8, cardId: "COPY"));
        var notFull = Teron(Side(Minion(1, 1, cardId: "M0"), Minion(9, 8, cardId: "COPY")), Minion(9, 8, cardId: "COPY"));

        Assert.Empty(Fight(withCopy, Side(Minion(1, 100)), oursFirst: true, Effects(typeof(RapidReanimation))).Lines("summoned our "));
        Assert.Empty(Fight(notFull, Side(Minion(1, 100)), oursFirst: true, Effects(typeof(RapidReanimation))).Lines("summoned our "));
    }

    [Fact]
    public void An_unused_power_summons_nothing()
    {
        // No minion was chosen: nothing was removed, a full board stays as it is.
        var ours = Side(FullBoard()) with { Extras = [Power] };

        Assert.Empty(Fight(ours, Side(Minion(1, 100)), oursFirst: true, Effects(typeof(RapidReanimation))).Lines("summoned our "));
    }

    [Fact]
    public void It_is_simulated_on_both_sides()
    {
        // The destroyed minion stood on the board the player saw: nothing hidden, no "not simulated".
        var ours = Teron(Side(FullBoard()), Minion(9, 8, cardId: "COPY"));

        Assert.Empty(CombatSimulator.Explain(ours, isOpponent: false));
        Assert.Empty(CombatSimulator.Explain(ours, isOpponent: true));
        var result = Fight(Side(Minion(1, 100, cardId: "WALL")), ours, oursFirst: false, Effects(typeof(RapidReanimation)));
        Assert.Equal("summoned their COPY 9/8 at 6", Assert.Single(result.Lines("summoned their ")));
    }
}
