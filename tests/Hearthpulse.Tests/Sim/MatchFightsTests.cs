using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Tracking;
using static Hearthpulse.Tests.Sim.SimTestKit;

namespace Hearthpulse.Tests.Sim;

/// <summary>
/// The saved fights the match page's "Rounds" tab shows (<see cref="MatchFights"/>): read by game from the local folder,
/// the forecast's verdict, the fight simulated again on request and stopped when asked, and the fight checked step by
/// step against the log.
/// </summary>
public sealed class MatchFightsTests : IDisposable
{
    private readonly string _dir = TestDataFolder.Scratch("hp-match-fights");

    public void Dispose() => TestDataFolder.TryDelete(_dir);

    private static SavedFight Simple(int turn, string result, CombatOdds? odds = null) => new()
    {
        Turn = turn,
        Ours = Side(Minion(5, 5) with { EntityId = 11 }),
        Theirs = Side(Minion(1, 1) with { EntityId = 21 }),
        OursFirst = true,
        Result = result,
        DamageDealt = result == "Win" ? 3 : 0,
        Odds = odds,
    };

    [Fact]
    public void A_games_fights_are_read_by_its_key_in_turn_order_and_a_game_without_a_file_has_none()
    {
        var store = new CombatCaptureStore(_dir);
        var saved = new SavedCaptures { Fights = [Simple(5, "Win"), Simple(3, "Loss")] };
        Assert.NotNull(store.Save("20261023123000|fights", saved));

        var fights = MatchFights.Load("20261023123000|fights", _dir);

        Assert.Equal([3, 5], fights.Select(f => f.Turn));
        Assert.Equal(["Loss", "Win"], fights.Select(f => f.Result));
        Assert.Empty(MatchFights.Load("20261023123000|other", _dir));
        Assert.All(fights, f => Assert.False(f.CanReplay));
    }

    [Theory]
    [InlineData(0.6, 0.1, 0.3, "Win", false)]
    [InlineData(0.6, 0.1, 0.3, "Loss", true)]
    [InlineData(0.2, 0.5, 0.3, "Tie", false)]
    [InlineData(0.4, 0.2, 0.4, "Loss", false)]
    [InlineData(0.4, 0.2, 0.4, "Tie", true)]
    public void The_forecast_missed_when_what_happened_had_a_smaller_share_than_the_most_likely(double win, double tie, double loss, string result, bool missed)
    {
        var odds = new CombatOdds(win, tie, loss, 0);

        Assert.Equal(missed, MatchFights.Missed(odds, result));
        Assert.Equal(missed, new RoundFight(Simple(4, result, odds)).Missed);
    }

    [Fact]
    public void Without_a_forecast_or_a_result_nothing_is_a_miss_and_a_tie_of_shares_goes_to_the_win()
    {
        Assert.False(MatchFights.Missed(null, "Loss"));
        Assert.False(MatchFights.Missed(new CombatOdds(0.9, 0, 0.1, 0), string.Empty));
        Assert.Equal("Win", MatchFights.MostLikely(new CombatOdds(0.4, 0.2, 0.4, 0)));
        Assert.Equal("Tie", MatchFights.MostLikely(new CombatOdds(0.2, 0.5, 0.3, 0)));
        Assert.Equal("Loss", MatchFights.MostLikely(new CombatOdds(0.1, 0.2, 0.7, 0)));
    }

    [Fact]
    public void A_fight_simulated_again_gives_todays_odds_and_a_cancelled_one_gives_none()
    {
        var fight = new RoundFight(Simple(4, "Win", new CombatOdds(0.5, 0, 0.5, 0)));

        var today = MatchFights.Recompute(fight, CardDb.Empty, null, CancellationToken.None);

        Assert.NotNull(today);
        Assert.Equal(1, today.Odds.Win, 3);
        Assert.Empty(today.Unsimulated);

        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        Assert.Null(MatchFights.Recompute(fight, CardDb.Empty, null, cancel.Token));
    }

    [Fact]
    public void A_fight_followed_to_the_end_of_its_log_lists_the_logs_attacks_with_their_cards()
    {
        var fight = new RoundFight(SimReplayTests.Picking(buffed: 13));

        var check = MatchFights.Check(fight, CardDb.Empty, Effects(typeof(SimReplayTests.PickBuff)));

        Assert.NotNull(check);
        Assert.True(fight.CanReplay);
        Assert.Null(check.First);
        Assert.False(check.Complete);
        Assert.False(check.Clean);
        Assert.Equal(2, check.Matched);
        Assert.Equal(
            [new FightAttack(1, "THEIR_X", true, "TEST_PICK"), new FightAttack(2, "OUR_B", false, "THEIR_X")],
            check.Attacks);
    }

    [Fact]
    public void A_fight_that_leaves_the_log_stops_the_count_at_its_first_divergence()
    {
        var check = MatchFights.Check(new RoundFight(SimReplayTests.Picking(buffed: 21)), CardDb.Empty, Effects(typeof(SimReplayTests.PickBuff)));

        Assert.NotNull(check);
        var first = Assert.IsType<Divergence>(check.First);
        Assert.Equal(1, first.Attack);
        Assert.Equal(1, check.Matched);
        Assert.Equal(ReplayCategory.Trigger, first.Category);
    }

    [Fact]
    public void A_fight_without_its_logs_course_is_not_checked()
    {
        Assert.Null(MatchFights.Check(new RoundFight(Simple(4, "Win")), CardDb.Empty));
    }
}
