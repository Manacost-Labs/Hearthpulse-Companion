#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Overlay;
#else
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Overlay;
#endif
using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.Core.Tracking;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>A round of the "Rounds" tab: the round as the replay shows it and, when the game kept it, its fight.</summary>
public sealed class MatchRoundItem(MatchRoundView round, RoundFightViewModel? fight, int combat, Action<int> open)
{
    public MatchRoundView Round { get; } = round;

    /// <summary>The round's fight with its forecast; null when the game kept no fight for this turn.</summary>
    public RoundFightViewModel? Fight { get; } = fight;

    // Imported files and Duos have combat steps even when no local simulator forecast was saved.
    public bool ShowCombatLink => Fight is null && combat >= 0;

    public string CombatLinkName => Loc.F("Match.Fight.ShowInReplayName", Round.Turn);

    public RelayCommand ShowCombat { get; } = new(() => open(combat));
}

/// <summary>
/// A regular attack of the step-by-step check: its number, who attacked whom in the real fight, and whether the
/// simulator made it the same (<see cref="StateKey"/> Win), went another way there (Loss: the highlighted row) or was not
/// checked that far (empty).
/// </summary>
public sealed record FightStepRow(string Number, string Attack, string Side, string State, string StateKey, bool Diverged, string Detail, string Tip)
    : IImmutableView;

/// <summary>
/// The fight of one Battlegrounds round on the match page (<see cref="RoundFight"/>): the forecast the app showed beside
/// what happened, whether it missed, what the simulator left out; on the player's request the fight simulated again
/// with today's simulator ("Recompute", cancellable) and played once with the log's random decisions ("Step by step").
/// Both run off the UI thread through <see cref="BackgroundWork"/>.
/// </summary>
public sealed class RoundFightViewModel : Observable
{
    private readonly RoundFight _fight;
    private readonly CardDb _cards;
    private readonly BackgroundWork _background;
    private CancellationTokenSource? _recompute;
    private bool _checking;
    private bool _stepsShown;
    private string _today = string.Empty;
    private string _todayNote = string.Empty;
    private string _todayKey = string.Empty;
    private string _todayTip = string.Empty;
    private string _stepsSummary = string.Empty;
    private IReadOnlyList<FightStepRow> _steps = [];

    internal RoundFightViewModel(RoundFight fight, CardDb cards, BackgroundWork background)
    {
        _fight = fight;
        _cards = cards;
        _background = background;
        if (fight.Odds is { } odds)
        {
            Forecast = OddsLine("Match.Fight.Forecast", odds);
            Lethal = LethalLine(odds);
            Missed = fight.Missed;
            Verdict = Loc.T(Missed ? "Match.Fight.Missed" : "Match.Fight.Hit");
            VerdictKey = Missed ? "Loss" : "Win";
            VerdictTip = VerdictText(odds, fight.Result);
        }
        else
        {
            Forecast = Loc.T("Match.Fight.NoForecast");
            Lethal = string.Empty;
        }

        Actual = fight.Result switch
        {
            "Win" => Loc.F("Match.Fight.Actual.Win", fight.DamageDealt),
            "Loss" => Loc.F("Match.Fight.Actual.Loss", fight.DamageTaken),
            "Tie" => Loc.T("Match.Fight.Actual.Tie"),
            _ => string.Empty,
        };
        var truncated = fight.Odds?.Truncated > 0;
        var count = fight.Unsimulated.Count + (truncated ? 1 : 0);
        var estimated = fight.Odds?.Estimated ?? 0;
        Unsimulated = Approximate(count, estimated);
        UnsimulatedTip = count > 0 ? UnsimulatedText(fight.Unsimulated, truncated, cards)
            : estimated > 0 ? Loc.T("Match.Fight.EstimatedTip")
            : string.Empty;
        BadgeForecast = fight.Odds is { } shown ? Loc.F("Match.Fight.Badge.Forecast", Percent(shown.Win, shown.Runs)) : Loc.T("Match.Fight.Badge.NoForecast");
        BadgeResult = fight.Result switch
        {
            "Win" => Loc.T("Match.Fight.Badge.Win"),
            "Loss" => Loc.T("Match.Fight.Badge.Loss"),
            "Tie" => Loc.T("Match.Fight.Badge.Tie"),
            _ => string.Empty,
        };
        BadgeTip = string.Join('\n', new[] { Forecast, Actual, Unsimulated, Loc.T("Match.Fight.BadgeTip") }.Where(s => s.Length > 0));
        ShowInReplayTip = Loc.T("Match.Fight.NoReplaySteps");
        Recompute = new RelayCommand(ToggleRecompute);
        ToggleSteps = new RelayCommand(OnToggleSteps);
        ShowInReplay = new RelayCommand(() =>
        {
            if (CanShowInReplay)
            {
                _show?.Invoke(this);
            }
        });
    }

    public int Turn => _fight.Turn;

    // ------------------------------------------------------------------------------------------------ the replay link

    private Action<RoundFightViewModel>? _show;
    private bool _focused;

    /// <summary>
    /// Ties the fight to the game's step-by-step replay: <paramref name="frame"/> is the first step of its combat (-1
    /// without one: <paramref name="hasSteps"/> tells whether the file has no steps at all or no combat on this turn), and
    /// <paramref name="show"/> opens the Replay tab there.
    /// </summary>
    internal void LinkReplay(int frame, bool hasSteps, Action<RoundFightViewModel> show)
    {
        ReplayFrame = frame;
        _show = show;
        ShowInReplayTip = frame >= 0 ? Loc.F("Match.Fight.ShowInReplayTip", Turn)
            : hasSteps ? Loc.F("Match.Fight.NoReplayCombat", Turn)
            : Loc.T("Match.Fight.NoReplaySteps");
        Raise(nameof(ReplayFrame));
        Raise(nameof(CanShowInReplay));
        Raise(nameof(ShowInReplayTip));
    }

    /// <summary>The first step of the fight's combat in the game's step-by-step replay; -1 when there is none.</summary>
    public int ReplayFrame { get; private set; } = -1;

    /// <summary>"Show in replay" can go somewhere; off (its tooltip says why) without the combat's steps.</summary>
    public bool CanShowInReplay => ReplayFrame >= 0;

    public string CombatLinkName => Loc.F("Match.Fight.ShowInReplayName", Turn);

    /// <summary>Where the button goes, or why it cannot.</summary>
    public string ShowInReplayTip { get; private set; }

    /// <summary>The Replay tab at the first step of this fight (the table, or the 3D board when it is chosen).</summary>
    public RelayCommand ShowInReplay { get; }

    /// <summary>The fight was opened from the Replay tab's badge: outlined on the Rounds tab.</summary>
    public bool Focused { get => _focused; internal set => Set(ref _focused, value); }

    /// <summary>The Replay tab's badge: "Forecast: 62% win", or that the fight had none.</summary>
    public string BadgeForecast { get; }

    /// <summary>The badge's "result: loss"; its colour key is <see cref="ResultKey"/>.</summary>
    public string BadgeResult { get; }

    /// <summary>What happened: Win, Loss or Tie (the theme's result colours).</summary>
    public string ResultKey => _fight.Result;

    /// <summary>The badge's tooltip: the whole forecast, the result, what was left out, and that a click opens Rounds.</summary>
    public string BadgeTip { get; }

    /// <summary>"Forecast: win 62% · tie 8% · loss 30%", or that the fight had none.</summary>
    public string Forecast { get; }

    /// <summary>"lethal to you 12% · lethal to them 3%"; empty when neither could happen.</summary>
    public string Lethal { get; }

    /// <summary>"Result: lost · 7 damage".</summary>
    public string Actual { get; }

    /// <summary>The forecast's most likely outcome is not what happened.</summary>
    public bool Missed { get; }

    /// <summary>"Forecast right" / "Forecast missed"; empty without a forecast.</summary>
    public string Verdict { get; } = string.Empty;

    /// <summary>The verdict's colour key: Win (right), Loss (missed).</summary>
    public string VerdictKey { get; } = string.Empty;

    public string VerdictTip { get; } = string.Empty;

    /// <summary>
    /// "≈ 2 effects not simulated" (the overlay's words), "≈ Odds are approximate" when only the opponent's values were
    /// estimated; empty when the odds are exact.
    /// </summary>
    public string Unsimulated { get; }

    /// <summary>Which effects, one line each: card, whose, why.</summary>
    public string UnsimulatedTip { get; }

    public RelayCommand Recompute { get; }

    public RelayCommand ToggleSteps { get; }

    /// <summary>Today's simulation runs; <see cref="Recompute"/> then cancels it.</summary>
    public bool Recomputing => _recompute is not null;

    public string RecomputeLabel => Loc.T(Recomputing ? "Match.Fight.Cancel" : "Match.Fight.Recompute");

    /// <summary>"Today: win 55% · …" after a recompute, "Simulating…" while it runs; empty before.</summary>
    public string Today { get => _today; private set => Set(ref _today, value); }

    /// <summary>Whether today's forecast would be right and what it still leaves out.</summary>
    public string TodayNote { get => _todayNote; private set => Set(ref _todayNote, value); }

    /// <summary>The note's colour key: Win (today right), Loss (today missed too).</summary>
    public string TodayKey { get => _todayKey; private set => Set(ref _todayKey, value); }

    public string TodayTip { get => _todayTip; private set => Set(ref _todayTip, value); }

    /// <summary>The log's course of the fight was kept: it can be played step by step.</summary>
    public bool CanReplay => _fight.CanReplay;

    public string NoReplayNote => CanReplay ? string.Empty : Loc.T("Match.Fight.NoTranscript");

    public bool Checking { get => _checking; private set => Set(ref _checking, value); }

    public bool StepsShown
    {
        get => _stepsShown;
        private set
        {
            if (Set(ref _stepsShown, value))
            {
                Raise(nameof(StepsLabel));
            }
        }
    }

    public string StepsLabel => Loc.T(StepsShown ? "Match.Fight.HideSteps" : "Match.Fight.Steps");

    /// <summary>"The simulator went another way at attack 4 of 9", or the clean outcome.</summary>
    public string StepsSummary { get => _stepsSummary; private set => Set(ref _stepsSummary, value); }

    public IReadOnlyList<FightStepRow> Steps { get => _steps; private set => Set(ref _steps, value); }

    /// <summary>Stops a recompute in progress (the page closed or showed another game).</summary>
    public void Cancel()
    {
        if (_recompute is { } running)
        {
            _recompute = null;
            running.Cancel();
            Today = string.Empty;
            RaiseRecompute();
        }
    }

    private void ToggleRecompute()
    {
        if (_recompute is not null)
        {
            Cancel();
            return;
        }

        RecomputeAsync().Forget("Fight recompute");
    }

    private async Task RecomputeAsync()
    {
        var run = new CancellationTokenSource();
        _recompute = run;
        Today = Loc.T("Match.Fight.Recomputing");
        TodayNote = string.Empty;
        TodayTip = string.Empty;
        RaiseRecompute();
        var (fight, cards, token) = (_fight, _cards, run.Token);
        RecomputedFight? result;
        var failed = false;
        try
        {
            result = await _background.RunAsync(() => MatchFights.Recompute(fight, cards, null, token)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Diag.Error("Recomputing a saved fight failed", ex);
            result = null;
            failed = true;
        }
        finally
        {
            run.Dispose();
        }

        if (_recompute != run)
        {
            // Cancelled (or another run started): what it found is not shown.
            return;
        }

        _recompute = null;
        RaiseRecompute();
        if (result is null)
        {
            Today = failed ? Loc.T("Match.Fight.RecomputeFailed") : string.Empty;
            return;
        }

        ShowToday(result);
    }

    private void ShowToday(RecomputedFight today)
    {
        Today = OddsLine("Match.Fight.Today", today.Odds);
        var missed = MatchFights.Missed(today.Odds, _fight.Result);
        var verdict = Loc.T(missed ? "Match.Fight.TodayMissed" : "Match.Fight.TodayHit");
        var truncated = today.Odds.Truncated > 0;
        var count = today.Unsimulated.Count + (truncated ? 1 : 0);
        var left = count > 0 ? Approximate(count, 0) : Loc.T("Match.Fight.TodayAllSimulated");
        TodayNote = verdict + " · " + left;
        TodayKey = missed ? "Loss" : "Win";
        TodayTip = string.Join('\n', new[]
        {
            VerdictText(today.Odds, _fight.Result),
            count > 0 ? UnsimulatedText(today.Unsimulated, truncated, _cards) : string.Empty,
        }.Where(s => s.Length > 0));
    }

    private void RaiseRecompute()
    {
        Raise(nameof(Recomputing));
        Raise(nameof(RecomputeLabel));
    }

    private void OnToggleSteps()
    {
        if (StepsShown)
        {
            StepsShown = false;
            return;
        }

        if (!CanReplay || Checking)
        {
            return;
        }

        StepsShown = true;
        if (Steps.Count == 0)
        {
            CheckAsync().Forget("Fight step by step");
        }
    }

    private async Task CheckAsync()
    {
        Checking = true;
        StepsSummary = Loc.T("Match.Fight.Checking");
        var (fight, cards) = (_fight, _cards);
        FightCheck? check;
        try
        {
            check = await _background.RunAsync(() => MatchFights.Check(fight, cards)).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Diag.Error("Replaying a saved fight failed", ex);
            check = null;
        }

        Checking = false;
        if (check is null)
        {
            StepsSummary = Loc.T("Match.Fight.CheckFailed");
            return;
        }

        Steps = StepRows(check, _cards);
        StepsSummary = Summary(check);
    }

    // ------------------------------------------------------------------------------------------------ texts

    /// <summary>The check as rows: attacks the simulator made the same, the first it did not (highlighted), the rest unchecked.</summary>
    internal static IReadOnlyList<FightStepRow> StepRows(FightCheck check, CardDb cards)
    {
        var rows = new List<FightStepRow>();
        var divergence = check.First;
        foreach (var a in check.Attacks)
        {
            var attack = Loc.F("Match.Fight.Step.Attack", Name(a.Attacker, cards), Name(a.Defender, cards));
            var side = Loc.T(a.AttackerIsOpponent ? "Match.Fight.Step.Theirs" : "Match.Fight.Step.Ours");
            var number = a.Number.ToString(CultureInfo.CurrentCulture);
            if (a.Number <= check.Matched)
            {
                rows.Add(new FightStepRow(number, attack, side, Loc.T("Match.Fight.Step.Matched"), "Win", false, string.Empty, string.Empty));
            }
            else if (a.Number == check.Matched + 1 && divergence is not null)
            {
                rows.Add(new FightStepRow(number, attack, side, Loc.T("Match.Fight.Step.Diverged"), "Loss", true,
                    DivergenceText(divergence, a, cards), CategoryText(divergence)));
            }
            else
            {
                rows.Add(new FightStepRow(number, attack, side, Loc.T("Match.Fight.Step.Unchecked"), string.Empty, false, string.Empty, string.Empty));
            }
        }

        if (divergence is not null && check.Matched >= check.Attacks.Count)
        {
            // Every attack the same, the end not: the final boards or the number of attacks differ.
            rows.Add(new FightStepRow(string.Empty, Loc.T("Match.Fight.Step.End"), string.Empty, Loc.T("Match.Fight.Step.Diverged"), "Loss", true,
                DivergenceText(divergence, null, cards), CategoryText(divergence)));
        }

        return rows;
    }

    internal static string Summary(FightCheck check)
    {
        if (check.First is { } first)
        {
            return first.Attack >= check.Attacks.Count
                ? Loc.T("Match.Fight.Summary.DivergedEnd")
                : Loc.F("Match.Fight.Summary.Diverged", first.Attack + 1, check.Attacks.Count);
        }

        if (!check.Complete)
        {
            return Loc.P("Match.Fight.Summary.Incomplete", check.Matched);
        }

        if (check.OutcomeMatches)
        {
            return Loc.T("Match.Fight.Summary.Clean");
        }

        var outcome = check.SimResult switch
        {
            "Win" => Loc.F("Match.Round.Won", check.SimDamage),
            "Loss" => Loc.F("Match.Round.Lost", check.SimDamage),
            _ => Loc.T("Match.Round.Tie"),
        };
        return Loc.F("Match.Fight.Summary.CleanOther", outcome);
    }

    /// <summary>The divergence in the player's words; <paramref name="attack"/> is the log's attack where it happened (null at the end).</summary>
    internal static string DivergenceText(Divergence d, FightAttack? attack, CardDb cards)
    {
        var card = Name(d.Card, cards);
        return d.Field switch
        {
            "attacker" when d.Card.Length > 0 && d.SimCard.Length > 0 => Loc.F("Match.Fight.Diverge.Attacker", card, Name(d.SimCard, cards)),
            "attacker" when d.SimCard.Length > 0 => Loc.F("Match.Fight.Diverge.ExtraAttack", Name(d.SimCard, cards)),
            "defender" when attack is not null => Loc.F("Match.Fight.Diverge.Defender", Name(attack.Attacker, cards), Name(attack.Defender, cards)),
            "attacks" => Loc.F("Match.Fight.Diverge.Attacks", d.Expected, d.Actual),
            "attack" => Loc.F("Match.Fight.Diverge.Attack", card, d.Expected, d.Actual),
            "health" => Loc.F("Match.Fight.Diverge.Health", card, d.Expected, d.Actual),
            "keywords" => Loc.F("Match.Fight.Diverge.Keywords", card),
            "present" when d.Expected.StartsWith("summoned", StringComparison.Ordinal) => Loc.F("Match.Fight.Diverge.Summoned", card),
            "present" when d.Expected == "alive" => Loc.F("Match.Fight.Diverge.Died", card),
            "present" when d.Expected == "not summoned" => Loc.F("Match.Fight.Diverge.ExtraSummon", card),
            "present" when d.Expected == "dead" => Loc.F("Match.Fight.Diverge.Survived", card),
            "position" => Loc.T("Match.Fight.Diverge.Position"),
            "engine" => Loc.T("Match.Fight.Diverge.Engine"),
            _ when d.Field.StartsWith("choice:", StringComparison.Ordinal) =>
                d.Card.Length > 0 ? Loc.F("Match.Fight.Diverge.Choice", card) : Loc.T("Match.Fight.Diverge.ChoiceAny"),
            _ => Loc.T("Match.Fight.Diverge.Other"),
        };
    }

    private static string CategoryText(Divergence d) =>
        Loc.F("Match.Fight.Category", Loc.T("Match.Fight.Category." + d.Category));

    private static string Name(string card, CardDb cards) => card.Length == 0 ? "?" : cards.NameOf(card);

    private static string OddsLine(string key, CombatOdds odds) =>
        Loc.F(key, Percent(odds.Win, odds.Runs), Percent(odds.Tie, odds.Runs), Percent(odds.Loss, odds.Runs));

    private static string LethalLine(CombatOdds odds)
    {
        var parts = new List<string>();
        if (odds.LethalTaken is { } taken && taken > 0)
        {
            parts.Add(Loc.F("Match.Fight.LethalTaken", Percent(taken, odds.Runs)));
        }

        if (odds.LethalDealt is { } dealt && dealt > 0)
        {
            parts.Add(Loc.F("Match.Fight.LethalDealt", Percent(dealt, odds.Runs)));
        }

        return string.Join(" · ", parts);
    }

    private static string VerdictText(CombatOdds odds, string result)
    {
        var likely = MatchFights.MostLikely(odds);
        if (Share(odds, result) is not { } actual)
        {
            return string.Empty;
        }

        return MatchFights.Missed(odds, result)
            ? Loc.F("Match.Fight.MissedTip", Outcome(likely), Percent(Share(odds, likely) ?? 0, odds.Runs), Outcome(result), Percent(actual, odds.Runs))
            : Loc.F("Match.Fight.HitTip", Outcome(result), Percent(actual, odds.Runs));
    }

    private static double? Share(CombatOdds odds, string outcome) => outcome switch
    {
        "Win" => odds.Win,
        "Tie" => odds.Tie,
        "Loss" => odds.Loss,
        _ => null,
    };

    private static string Outcome(string outcome) => Loc.T("Match.Fight.Outcome." + outcome);

    /// <summary>
    /// The odds' "≈" line in the overlay's words (<c>Overlay.Odds.Unsimulated</c>, <c>Overlay.Odds.Estimated</c>): the
    /// effects left out, else that values were estimated; empty for exact odds.
    /// </summary>
    internal static string Approximate(int unsimulated, int estimated) =>
        unsimulated > 0 ? Loc.F("Match.Fight.Approximate", Loc.P("Overlay.Odds.Unsimulated", unsimulated))
        : estimated > 0 ? Loc.F("Match.Fight.Approximate", Loc.T("Overlay.Odds.Estimated"))
        : string.Empty;

    /// <summary>The effects the simulator left out, one line each, under a title.</summary>
    internal static string UnsimulatedText(IReadOnlyList<UnsimulatedItem> items, bool truncated, CardDb cards)
    {
        var lines = new List<string> { Loc.T("Match.Fight.UnsimulatedTitle") };
        foreach (var item in items)
        {
            var name = cards.NameOf(item.CardId);
            lines.Add(Loc.F("Match.Fight.UnsimulatedItem",
                item.Golden ? Loc.F("Match.Round.Golden", name) : name,
                Loc.T(item.IsOpponent ? "Match.Fight.Side.Theirs" : "Match.Fight.Side.Ours"),
                Loc.T("Match.Fight.Reason." + item.Reason)));
        }

        if (truncated)
        {
            lines.Add(Loc.T("Match.Fight.Reason.Truncated"));
        }

        return string.Join('\n', lines);
    }

    /// <summary>A share as the overlay writes it: whole percent, a bound near 0 and 100 % for a simulated number.</summary>
    internal static string Percent(double value, int runs) =>
        runs <= 0 ? OverlayFormat.Percent(value)
        : value < OverlayFormat.HalfStep ? OverlayFormat.Below(0.001, 1)
        : value > 0.9995 ? OverlayFormat.Above(0.999, 1)
        : OverlayFormat.Percent(value, value is < 0.0095 or > 0.9905 ? 1 : 0);
}
