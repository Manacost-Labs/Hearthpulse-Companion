using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Stats;
using Hearthpulse.Core.Tracking;
using WpfFight = Hearthpulse.App.Main.Match.RoundFightViewModel;
using AvaFight = Hearthpulse.UI.Main.Match.RoundFightViewModel;
using WpfMain = Hearthpulse.App.Main.MainViewModel;
using AvaMain = Hearthpulse.UI.Main.MainViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// A round's fight on the match page's "Rounds" tab, in both hosts: the forecast beside what happened and whether it
/// missed, what the simulator left out, today's simulation on request (cancellable, off the UI thread) and the fight
/// step by step with the first divergence highlighted; and the Battlegrounds page's forecast line.
/// </summary>
public sealed class RoundFightContractTests
{
    public RoundFightContractTests() => Loc.Instance.SetLanguage(Loc.English);

    private static SavedFight Fight(string result, CombatOdds? odds) => new()
    {
        Turn = 6,
        Ours = new SimSide([SimMinion.Create("OURS", 5, 5) with { EntityId = 11 }]),
        Theirs = new SimSide([SimMinion.Create("THEIRS", 1, 1) with { EntityId = 21 }]),
        OursFirst = true,
        Result = result,
        DamageTaken = result == "Loss" ? 7 : 0,
        DamageDealt = result == "Win" ? 3 : 0,
        Odds = odds,
    };

    private static string P(double share) => AvaFight.Percent(share, 1000);

    private static readonly CombatOdds Favoured = new(0.62, 0.08, 0.30, 0) { Runs = 1000, LethalTaken = 0.12 };

    /// <summary>Work held until the test lets it run: the recompute is still going when it is cancelled.</summary>
    private sealed class Held
    {
        public Func<object?>? Work { get; set; }

        public TaskCompletionSource<object?> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<T> Run<T>(Func<T> work)
        {
            Work = () => work();
            return Done.Task.ContinueWith(t => (T)t.Result!, TaskScheduler.Default);
        }

        public void Release() => Done.SetResult(Work!());
    }

    private sealed class WpfHeld(Held held) : Hearthpulse.App.Infrastructure.BackgroundWork
    {
        public override Task<T> RunAsync<T>(Func<T> work) => held.Run(work);
    }

    private sealed class AvaHeld(Held held) : Hearthpulse.UI.Infrastructure.BackgroundWork
    {
        public override Task<T> RunAsync<T>(Func<T> work) => held.Run(work);
    }

    private static dynamic Create(bool wpf, SavedFight saved, Held? held = null) => wpf
        ? new WpfFight(new RoundFight(saved), CardDb.Empty, held is null ? Hearthpulse.App.Infrastructure.BackgroundWork.Inline : new WpfHeld(held))
        : new AvaFight(new RoundFight(saved), CardDb.Empty, held is null ? Hearthpulse.UI.Infrastructure.BackgroundWork.Inline : new AvaHeld(held));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_forecast_stands_beside_the_result_and_a_miss_is_marked(bool wpf)
    {
        var lost = Create(wpf, Fight("Loss", Favoured));

        Assert.Equal(Loc.F("Match.Fight.Forecast", P(0.62), P(0.08), P(0.30)), (string)lost.Forecast);
        Assert.Equal(Loc.F("Match.Fight.LethalTaken", P(0.12)), (string)lost.Lethal);
        Assert.Equal(Loc.F("Match.Fight.Actual.Loss", 7), (string)lost.Actual);
        Assert.True((bool)lost.Missed);
        Assert.Equal(("Loss", Loc.T("Match.Fight.Missed")), ((string)lost.VerdictKey, (string)lost.Verdict));
        Assert.Contains(P(0.62), (string)lost.VerdictTip, StringComparison.Ordinal);

        var won = Create(wpf, Fight("Win", Favoured));
        Assert.False((bool)won.Missed);
        Assert.Equal(("Win", Loc.T("Match.Fight.Hit")), ((string)won.VerdictKey, (string)won.Verdict));

        var none = Create(wpf, Fight("Win", null));
        Assert.Equal(Loc.T("Match.Fight.NoForecast"), (string)none.Forecast);
        Assert.Equal(string.Empty, (string)none.Verdict);
        Assert.Equal(string.Empty, (string)none.Lethal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void What_the_simulator_left_out_is_counted_and_listed(bool wpf)
    {
        var whole = Create(wpf, Fight("Win", Favoured));
        Assert.Equal(string.Empty, (string)whole.Unsimulated);

        var cut = Create(wpf, Fight("Win", Favoured with { Truncated = 3 }));
        // The overlay's words behind its "≈" mark (Overlay.Odds.Unsimulated), so the two never say it differently.
        Assert.Equal(Loc.F("Match.Fight.Approximate", Loc.P("Overlay.Odds.Unsimulated", 1)), (string)cut.Unsimulated);
        Assert.StartsWith("≈ ", (string)cut.Unsimulated, StringComparison.Ordinal);
        Assert.Contains(Loc.T("Match.Fight.Reason.Truncated"), (string)cut.UnsimulatedTip, StringComparison.Ordinal);

        // Only estimated values: the odds are still marked approximate, as the overlay marks them.
        var estimated = Create(wpf, Fight("Win", Favoured with { Estimated = 2 }));
        Assert.Equal(Loc.F("Match.Fight.Approximate", Loc.T("Overlay.Odds.Estimated")), (string)estimated.Unsimulated);
        Assert.Equal(Loc.T("Match.Fight.EstimatedTip"), (string)estimated.UnsimulatedTip);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_replay_badge_says_the_forecast_win_and_the_result(bool wpf)
    {
        var lost = Create(wpf, Fight("Loss", Favoured));

        Assert.Equal(Loc.F("Match.Fight.Badge.Forecast", P(0.62)), (string)lost.BadgeForecast);
        Assert.Equal(Loc.T("Match.Fight.Badge.Loss"), (string)lost.BadgeResult);
        Assert.Equal("Loss", (string)lost.ResultKey);
        Assert.EndsWith(Loc.T("Match.Fight.BadgeTip"), (string)lost.BadgeTip, StringComparison.Ordinal);
        Assert.Equal(Loc.T("Match.Fight.Badge.NoForecast"), (string)Create(wpf, Fight("Win", null)).BadgeForecast);
        // Not tied to a replay yet: the button is off and says why.
        Assert.False((bool)lost.CanShowInReplay);
        Assert.Equal(Loc.T("Match.Fight.NoReplaySteps"), (string)lost.ShowInReplayTip);
    }

    [Fact]
    public void The_list_of_left_out_effects_names_card_side_and_reason()
    {
        var text = AvaFight.UnsimulatedText(
            [new UnsimulatedItem("X1", Golden: true, IsOpponent: true, UnsimulatedReason.MissingEffect, Extra: false)], truncated: false, CardDb.Empty);

        var lines = text.Split('\n');
        Assert.Equal(Loc.T("Match.Fight.UnsimulatedTitle"), lines[0]);
        Assert.Equal(Loc.F("Match.Fight.UnsimulatedItem", Loc.F("Match.Round.Golden", CardDb.Empty.NameOf("X1")),
            Loc.T("Match.Fight.Side.Theirs"), Loc.T("Match.Fight.Reason.MissingEffect")), lines[1]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Recompute_shows_todays_odds_beside_the_saved_ones(bool wpf)
    {
        var vm = Create(wpf, Fight("Win", new CombatOdds(0.2, 0, 0.8, 0) { Runs = 1000 }));
        Assert.True((bool)vm.Missed);

        vm.Recompute.Execute(null);

        Assert.False((bool)vm.Recomputing);
        Assert.StartsWith(Loc.T("Match.Fight.Today")[..Loc.T("Match.Fight.Today").IndexOf('{', StringComparison.Ordinal)], (string)vm.Today, StringComparison.Ordinal);
        Assert.Equal("Win", (string)vm.TodayKey);
        Assert.Equal(Loc.T("Match.Fight.TodayHit") + " · " + Loc.T("Match.Fight.TodayAllSimulated"), (string)vm.TodayNote);
        Assert.Equal(Loc.T("Match.Fight.Recompute"), (string)vm.RecomputeLabel);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_cancelled_recompute_shows_nothing_when_its_work_ends(bool wpf)
    {
        var held = new Held();
        var vm = Create(wpf, Fight("Win", Favoured), held);

        vm.Recompute.Execute(null);
        Assert.True((bool)vm.Recomputing);
        Assert.Equal(Loc.T("Match.Fight.Cancel"), (string)vm.RecomputeLabel);
        Assert.Equal(Loc.T("Match.Fight.Recomputing"), (string)vm.Today);

        vm.Recompute.Execute(null);
        Assert.False((bool)vm.Recomputing);
        Assert.Equal(string.Empty, (string)vm.Today);

        held.Release();
        await Task.Delay(50);
        Assert.Equal(string.Empty, (string)vm.Today);
        Assert.Equal(string.Empty, (string)vm.TodayNote);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_fight_without_the_logs_course_cannot_be_played_step_by_step(bool wpf)
    {
        var vm = Create(wpf, Fight("Win", Favoured));

        Assert.False((bool)vm.CanReplay);
        Assert.Equal(Loc.T("Match.Fight.NoTranscript"), (string)vm.NoReplayNote);
        vm.ToggleSteps.Execute(null);
        Assert.False((bool)vm.StepsShown);
    }

    private static FightCheck Check(int matched, Divergence? first, bool complete = true) => new()
    {
        Attacks = [new FightAttack(1, "A", false, "B"), new FightAttack(2, "B", true, "A"), new FightAttack(3, "A", false, "C")],
        Matched = matched,
        First = first,
        Complete = complete,
        Result = "Win",
        SimResult = first is null ? "Win" : string.Empty,
        SimDamage = 3,
        LogDamage = 3,
    };

    [Fact]
    public void The_first_attack_the_simulator_made_otherwise_is_the_highlighted_row()
    {
        var divergence = new Divergence(1, 12, "B", "defender", "A", "C", ReplayCategory.Target, []);

        var rows = AvaFight.StepRows(Check(1, divergence), CardDb.Empty);

        Assert.Equal(["Win", "Loss", string.Empty], rows.Select(r => r.StateKey));
        Assert.Equal([false, true, false], rows.Select(r => r.Diverged));
        Assert.Equal(Loc.F("Match.Fight.Diverge.Defender", CardDb.Empty.NameOf("B"), CardDb.Empty.NameOf("A")), rows[1].Detail);
        Assert.Equal(Loc.F("Match.Fight.Category", Loc.T("Match.Fight.Category.Target")), rows[1].Tip);
        Assert.Equal(Loc.F("Match.Fight.Summary.Diverged", 2, 3), AvaFight.Summary(Check(1, divergence)));
        Assert.Equal(rows.Select(r => (r.StateKey, r.Diverged, r.Detail)), WpfFight.StepRows(Check(1, divergence), CardDb.Empty).Select(r => (r.StateKey, r.Diverged, r.Detail)));
    }

    [Fact]
    public void Every_attack_the_same_but_not_the_end_adds_an_end_row()
    {
        var divergence = new Divergence(3, 0, string.Empty, "attacks", "3", "4", ReplayCategory.Other, []);

        var rows = AvaFight.StepRows(Check(3, divergence), CardDb.Empty);

        Assert.Equal(4, rows.Count);
        Assert.All(rows.Take(3), r => Assert.Equal("Win", r.StateKey));
        Assert.True(rows[3].Diverged);
        Assert.Equal(Loc.F("Match.Fight.Diverge.Attacks", "3", "4"), rows[3].Detail);
        Assert.Equal(Loc.T("Match.Fight.Summary.DivergedEnd"), AvaFight.Summary(Check(3, divergence)));
    }

    [Fact]
    public void A_clean_replay_and_an_incomplete_log_say_so()
    {
        Assert.Equal(Loc.T("Match.Fight.Summary.Clean"), AvaFight.Summary(Check(3, null)));
        Assert.Equal(Loc.P("Match.Fight.Summary.Incomplete", 2), AvaFight.Summary(Check(2, null, complete: false)));
        Assert.All(AvaFight.StepRows(Check(3, null), CardDb.Empty), r => Assert.False(r.Diverged));
    }

    [Fact]
    public void The_battlegrounds_page_line_counts_the_forecasts_that_were_right()
    {
        Assert.Equal((string.Empty, string.Empty), WpfMain.SimAccuracyLine(new BgSimAccuracy(0, 0, 0, 0)));

        var (line, tip) = AvaMain.SimAccuracyLine(new BgSimAccuracy(20, 13, 10, 8));

        Assert.Equal(Loc.P("Stats.Bg.SimAccuracy", 20, 0.65.ToString("P0", System.Globalization.CultureInfo.CurrentCulture)), line);
        Assert.Contains("20", line, StringComparison.Ordinal);
        Assert.StartsWith(Loc.T("Stats.Bg.SimAccuracyTip"), tip, StringComparison.Ordinal);
        Assert.EndsWith(Loc.F("Stats.Bg.SimAccuracyDamage", 8, 10), tip, StringComparison.Ordinal);
        Assert.Equal((line, tip), WpfMain.SimAccuracyLine(new BgSimAccuracy(20, 13, 10, 8)));
    }
}
