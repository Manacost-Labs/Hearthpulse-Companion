using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Tracking;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

public sealed partial class DuosReplayTests
{
    private static string[] PartnerOpens(bool visual = false) =>
    [
        .. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
        .. Entity(101, "BG26_801", Me, "PLAY", "MINION", "ATK=4", "HEALTH=6", "ZONE_POSITION=1"),
        Game("TURN", 2),
        .. visual ? new[] { Game("BOARD_VISUAL_STATE", 2) } : Array.Empty<string>(),
        Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
        Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4),
        Tag(50, "ZONE", "REMOVEDFROMGAME"), Tag(51, "ZONE", "REMOVEDFROMGAME"), Tag(52, "ZONE", "REMOVEDFROMGAME"),
        Tag(30, "ZONE", "SETASIDE"), Tag(101, "ZONE", "SETASIDE"), Tag(10, "ZONE", "SETASIDE"),
        .. Entity(121, "TB_BaconShop_HERO_08", Me, "PLAY", "HERO", "HEALTH=20", "PLAYER_ID=5", "PLAYER_LEADERBOARD_PLACE=4"),
        Player("HERO_ENTITY", 121), Tag(10, "PLAYER_LEADERBOARD_PLACE", 2),
        .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ATK=4", "HEALTH=4", "ZONE_POSITION=1"),
        .. Entity(110, "BG20_HERO_102", Bob, "PLAY", "HERO", "HEALTH=30", "PLAYER_ID=4"), Tag(3, "HERO_ENTITY", 110),
        .. Entity(111, "BGS_119", Bob, "PLAY", "MINION", "ATK=1", "HEALTH=2", "ZONE_POSITION=1"),
        Start("ATTACK", 120), Game("PROPOSED_DEFENDER", 111), Tag(111, "DAMAGE", 4), Tag(120, "DAMAGE", 1), End,
    ];

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void The_first_fighter_and_the_visual_signal_describe_the_same_round(bool visual, bool late)
    {
        var (game, recorder, tracker) = Play([.. PartnerOpens(visual),
            .. late ? new[] { Game("BOARD_VISUAL_STATE", 2) } : Array.Empty<string>(),
            Start("ATTACK", 121), Tag(110, "DAMAGE", 9), End,
            Player("HERO_ENTITY", 10), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            .. visual || late ? new[] { Game("BOARD_VISUAL_STATE", 1) } : Array.Empty<string>(),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            Game("TURN", 3), Player("BACON_CURRENT_COMBAT_PLAYER_ID", 0), Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 0),
        ]);
        var match = Assert.Single(tracker.Combats);
        Assert.Equal((1, "Win", 9), (match.Turn, match.Result, match.DamageDealt));
        Assert.NotNull(match.Odds);
        var capture = Assert.Single(tracker.Captures);
        Assert.Equal(0, capture.CombatIndex);
        Assert.Equal(Partner, capture.Capture.Ours.PlayerId);
        Assert.Equal(Me, capture.Capture.Ours.Teammate?.PlayerId);
        Assert.False(tracker.BuildView(game).InCombat);
        Assert.Equal("Win", Assert.Single(tracker.ReplayData(game).Rounds, r => r.Turn == 1).Result);
        Assert.Single(recorder.Events, e => e == "f WIN 0 9");
    }

    [Fact]
    public void Only_a_positive_local_fighter_in_an_even_Duos_turn_can_start_a_fight()
    {
        foreach (var lines in new[]
        {
            HdtSetup().Append(Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner)),
            HdtSetup().Append(Game("TURN", 2)).Append(Tag(3, "BACON_CURRENT_COMBAT_PLAYER_ID", 4)),
            HdtSetup().Append(Game("TURN", 2)).Append(Player("BACON_CURRENT_COMBAT_PLAYER_ID", 0)),
            Setup.Append(Game("TURN", 2)).Append(Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me)),
        })
        {
            var (game, recorder, tracker) = Play([.. lines]);
            Assert.False(tracker.BuildView(game).InCombat);
            Assert.Empty(tracker.Captures);
            Assert.DoesNotContain(recorder.Events, e => e.StartsWith("F ", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void The_phase_flag_can_be_the_only_combat_boundary()
    {
        var (game, recorder, tracker) = Play([.. PartnerOpens().Select(s =>
                s == Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner) ? Game("BACON_IN_COMBAT_PHASE", 1) : s),
            Start("ATTACK", 121), Tag(110, "DAMAGE", 7), End,
            Game("BACON_IN_COMBAT_PHASE", 0), Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
        ]);
        Assert.False(tracker.BuildView(game).InCombat);
        Assert.Single(tracker.Captures);
        Assert.Equal(7, Assert.Single(tracker.Combats).DamageDealt);
        Assert.Single(recorder.Events, e => e == "f WIN 0 7");
    }

    [Fact]
    public void History_rejects_an_attack_by_an_unconfirmed_combat_hero_just_like_the_replay()
    {
        var (_, recorder, tracker) = Play([.. PartnerOpens(),
            .. Entity(125, "TB_BaconShop_HERO_12", Me, "PLAY", "HERO", "HEALTH=30", "PLAYER_ID=7"),
            Player("HERO_ENTITY", 125), Start("ATTACK", 125), Tag(110, "DAMAGE", 7), End, Game("TURN", 3),
        ]);
        var round = Assert.Single(tracker.Combats);
        Assert.Equal(("Tie", 0), (round.Result, round.DamageDealt));
        Assert.Single(recorder.Events, e => e == "f TIE 0 0");
    }

    [Fact]
    public void The_next_shop_cannot_turn_a_draw_into_a_win()
    {
        var (game, recorder, tracker) = Play([.. PartnerOpens(),
            Start("DEATHS", 0), Tag(120, "ZONE", "GRAVEYARD"), Tag(111, "ZONE", "GRAVEYARD"), End,
            Start("TRIGGER", 46), Tag(101, "ZONE", "PLAY"), Player("HERO_ENTITY", 10), End,
            Game("TURN", 3),
        ]);
        var result = Assert.Single(tracker.Combats);
        Assert.Equal(("Tie", 0, 0), (result.Result, result.DamageTaken, result.DamageDealt));
        Assert.Equal("Tie", Assert.Single(tracker.ReplayData(game).Rounds, r => r.Turn == 1).Result);
        Assert.Contains("f TIE 0 0", recorder.Events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void History_and_replay_agree_on_team_damage_while_the_partner_fights(bool shared)
    {
        var (_, recorder, tracker) = Play([.. PartnerOpens(),
            Start("ATTACK", 110), Tag(121, "DAMAGE", 5),
            .. shared ? new[] { Tag(10, "DAMAGE", 5) } : Array.Empty<string>(), End, Game("TURN", 3),
        ]);
        var result = Assert.Single(tracker.Combats);
        Assert.Equal(shared ? ("Loss", 5) : ("Tie", 0), (result.Result, result.DamageTaken));
        Assert.Contains(shared ? "f LOSS 5 0" : "f TIE 0 0", recorder.Events);
    }

    [Fact]
    public void The_partner_can_attack_before_their_portrait_is_selected()
    {
        var (_, _, tracker) = Play([.. PartnerOpens().Where(s => s != Player("HERO_ENTITY", 121)),
            Player("HERO_ENTITY", 121), Game("TURN", 3),
        ]);
        var fight = Assert.Single(tracker.Captures).Capture.Ours;
        Assert.Equal(Partner, fight.PlayerId);
        Assert.Equal(Me, fight.Teammate?.PlayerId);
        Assert.True(fight.Teammate?.IsLocalTavernBoard);
        Assert.Equal("BG26_801", Assert.Single(tracker.LastOwnBoard).CardId);
    }

    [Fact]
    public void A_late_fighter_signal_does_not_replace_our_tavern_board_with_the_partners()
    {
        var signals = PartnerOpens().ToList();
        var fighter = Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner);
        Assert.True(signals.Remove(fighter));
        signals.Insert(signals.IndexOf(Start("ATTACK", 120)), fighter);
        var (_, _, tracker) = Play([.. signals]);
        var fight = Assert.Single(tracker.Captures).Capture.Ours;
        Assert.Equal(Partner, fight.PlayerId);
        Assert.Equal("BG26_801", Assert.Single(fight.Teammate!.Minions).CardId);
        Assert.Equal("BG26_801", Assert.Single(tracker.LastOwnBoard).CardId);
    }

    [Fact]
    public void The_last_tavern_board_is_ours_even_when_the_partner_opens()
    {
        var (game, _, tracker) = Play(PartnerOpens(visual: true));
        Assert.Equal("BG26_801", Assert.Single(tracker.LastOwnBoard).CardId);
        var round = Assert.Single(tracker.ReplayData(game).Rounds, r => r.Turn == 1);
        Assert.Equal("BG26_801", Assert.Single(round.Board).CardId);
        Assert.Equal(30, round.Health);
        Assert.Equal("BG25_011", Assert.Single(Assert.Single(tracker.Captures).Capture.Ours.Minions).CardId);
    }

    [Fact]
    public void The_local_panel_and_history_keep_the_tavern_hero_when_the_partner_finishes()
    {
        var (game, _, tracker) = Play([.. PartnerOpens(visual: true), Player("PLAYSTATE", "WON")]);
        var row = GameRecords.Build(game, tracker, CardDb.Empty, null, "test");
        Assert.NotNull(row);
        Assert.Equal(("TB_BaconShop_HERO_50", 2, "Win"), (row.HeroCardId, row.Placement, row.Result));
        var view = tracker.BuildView(game);
        Assert.Equal((row.HeroCardId, row.Placement, 30), (view.HeroCardId, view.Place, view.Health));
    }

    [Fact]
    public void The_local_lobby_slot_and_final_placement_survive_a_temporary_partner_portrait()
    {
        var (game, recorder, tracker) = Play([.. PartnerOpens(visual: true), Player("PLAYSTATE", "WON"), Tag(10, "PLAYER_LEADERBOARD_PLACE", 1)]);
        var replay = tracker.ReplayData(game);
        Assert.True(tracker.FinalPlaceKnown);
        Assert.Equal("TB_BaconShop_HERO_50", Assert.Single(replay.Lobby, l => l.Local).HeroCardId);
        var text = recorder.Battlegrounds.Text(TeamHeader, replay);
        Assert.Contains("R 1", text.Split('\n').Select(x => x.TrimEnd()));
        Assert.DoesNotContain("TB_BaconShop_HERO_08", text, StringComparison.Ordinal);
    }
}
