using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Tracking;
using CombatEventKind = Hearthpulse.Core.Tracking.BattlegroundsTracker.CombatEventKind;
using CombatTranscript = Hearthpulse.Core.Tracking.BattlegroundsTracker.CombatTranscript;

namespace Hearthpulse.Core.Replay;

/// <summary>
/// One fight of a Battlegrounds game as the player's machine kept it (<see cref="CombatCaptureStore"/>): the boards the
/// simulator was given, the forecast the app showed, what happened, and the log's course of the fight when it was
/// recorded. The match page's "Rounds" tab shows it beside the round of the same turn.
/// </summary>
public sealed class RoundFight
{
    internal RoundFight(SavedFight saved)
    {
        Saved = saved;
        Unsimulated = [.. CombatSimulator.Explain(saved.Ours, isOpponent: false), .. CombatSimulator.Explain(saved.Theirs, isOpponent: true)];
    }

    internal SavedFight Saved { get; }

    /// <summary>The turn of the fight: the round's <see cref="BattlegroundsRound.Turn"/>.</summary>
    public int Turn => Saved.Turn;

    /// <summary>Win, Loss or Tie from the player's side.</summary>
    public string Result => Saved.Result;

    public int DamageTaken => Saved.DamageTaken;

    public int DamageDealt => Saved.DamageDealt;

    /// <summary>The odds the app showed for the fight; null when it had none.</summary>
    public CombatOdds? Odds => Saved.Odds;

    /// <summary>What the forecast left out: one item per minion or player-level card whose effect did not run.</summary>
    public IReadOnlyList<UnsimulatedItem> Unsimulated { get; }

    /// <summary>The log's course of the fight was kept: the fight can be replayed step by step (<see cref="MatchFights.Check"/>).</summary>
    public bool CanReplay => Saved.Transcript is not null;

    /// <summary>The forecast's most likely outcome is not what happened (<see cref="MatchFights.Missed"/>).</summary>
    public bool Missed => MatchFights.Missed(Odds, Result);
}

/// <summary>A regular attack of the log: its number, the attacker's and the defender's card (as logged) and whose the attacker was.</summary>
public sealed record FightAttack(int Number, string Attacker, bool AttackerIsOpponent, string Defender);

/// <summary>
/// A fight replayed once on its saved boards with every random decision the log's (<see cref="MatchFights.Check"/>): the
/// log's regular attacks, how many of them the simulator made the same, and the first place it left the log.
/// </summary>
public sealed record FightCheck
{
    /// <summary>The log's regular attacks in order.</summary>
    public IReadOnlyList<FightAttack> Attacks { get; init; } = [];

    /// <summary>Regular attacks the simulator made the same before it stopped or diverged.</summary>
    public int Matched { get; init; }

    /// <summary>The first divergence; null when the simulator followed the log as far as the log goes.</summary>
    public Divergence? First { get; init; }

    /// <summary>The log reached the fight's end (an incomplete log stops the check where it stops).</summary>
    public bool Complete { get; init; }

    /// <summary>The fight's real result: Win, Loss or Tie.</summary>
    public string Result { get; init; } = string.Empty;

    /// <summary>The replay's result; empty when it stopped before the end.</summary>
    public string SimResult { get; init; } = string.Empty;

    /// <summary>Hero damage of the replay (to the loser); -1 when unknown.</summary>
    public int SimDamage { get; init; } = -1;

    /// <summary>Hero damage the log recorded (to the loser).</summary>
    public int LogDamage { get; init; }

    /// <summary>Replayed to the end of a complete log without a divergence.</summary>
    public bool Clean => Complete && First is null;

    /// <summary>The replay's result and hero damage are the log's.</summary>
    public bool OutcomeMatches => SimResult == Result && (Result == "Tie" || SimDamage == LogDamage);
}

/// <summary>A saved fight simulated again with today's simulator: its odds and what it still leaves out.</summary>
public sealed record RecomputedFight(CombatOdds Odds, IReadOnlyList<UnsimulatedItem> Unsimulated);

/// <summary>
/// The saved fights of the player's Battlegrounds games for the match page: read from this machine only, never sent
/// anywhere. Everything here reads files or simulates, so it runs off the UI thread.
/// </summary>
public static class MatchFights
{
    private static readonly string[] Outcomes = ["Win", "Tie", "Loss"];

    /// <summary>The fights of the game with <paramref name="gameKey"/>, by turn; none when it kept none.</summary>
    public static IReadOnlyList<RoundFight> Load(string gameKey, string directory)
    {
        var saved = new CombatCaptureStore(directory).Load(CombatCaptureStore.FileNameFor(gameKey));
        return saved is null ? [] : saved.Fights.Select(f => new RoundFight(f)).OrderBy(f => f.Turn).ToList();
    }

    /// <summary>The forecast's most likely outcome: Win, Tie or Loss (a tie between shares goes to the first of these).</summary>
    public static string MostLikely(CombatOdds odds)
    {
        var shares = new[] { odds.Win, odds.Tie, odds.Loss };
        var best = 0;
        for (var i = 1; i < shares.Length; i++)
        {
            if (shares[i] > shares[best])
            {
                best = i;
            }
        }

        return Outcomes[best];
    }

    /// <summary>
    /// The forecast missed: what happened had a smaller share than the most likely outcome. A fight without a forecast
    /// or a result is never a miss.
    /// </summary>
    public static bool Missed(CombatOdds? odds, string result)
    {
        if (odds is null || Array.IndexOf(Outcomes, result) < 0)
        {
            return false;
        }

        var actual = result switch { "Win" => odds.Win, "Tie" => odds.Tie, _ => odds.Loss };
        return actual < Math.Max(odds.Win, Math.Max(odds.Tie, odds.Loss));
    }

    /// <summary>
    /// The fight simulated again with today's simulator: the same boards, each minion's "not simulated" flag decided
    /// again by today's cards and effects, the opponent's values the player could not see during the game used (the
    /// game is over). Null when <paramref name="cancel"/> stopped it.
    /// </summary>
    public static RecomputedFight? Recompute(RoundFight fight, CardDb cards, EffectRegistry? effects, CancellationToken cancel)
    {
        effects ??= EffectRegistry.Default;
        var (capture, options) = fight.Saved.Today(cards, effects);
        options = options with
        {
            // The player asked for it and waits: more runs and time than a live fight gets, still stopped at a fine precision.
            Runs = 20000,
            TimeBudget = TimeSpan.FromSeconds(5),
            TargetHalfWidth = 0.005,
            Cancel = cancel,
        };
        var odds = CombatSimulator.Run(capture.Ours, capture.Theirs, capture.OursFirst, options);
        if (cancel.IsCancellationRequested)
        {
            return null;
        }

        var unsimulated = CombatSimulator.Explain(SimInputs.PostGame(capture.Ours), isOpponent: false, effects)
            .Concat(CombatSimulator.Explain(SimInputs.PostGame(capture.Theirs), isOpponent: true, effects))
            .ToList();
        return new RecomputedFight(odds, unsimulated);
    }

    /// <summary>
    /// The fight replayed once on its saved boards, every random decision answered from the log (<see cref="FightReplay"/>):
    /// with chance taken out, the first place the simulator leaves the real fight points at the engine. Null when the
    /// log's course of the fight was not kept.
    /// </summary>
    public static FightCheck? Check(RoundFight fight, CardDb cards, EffectRegistry? effects = null)
    {
        if (fight.Saved.Transcript is not { } transcript || FightReplay.Replay(string.Empty, fight.Saved, cards, effects) is not { } replayed)
        {
            return null;
        }

        return new FightCheck
        {
            Attacks = Attacks(transcript, fight.Saved),
            Matched = replayed.First?.Attack ?? replayed.Attacks,
            First = replayed.First,
            Complete = replayed.Complete,
            Result = replayed.Result,
            SimResult = replayed.SimResult,
            SimDamage = replayed.SimDamage,
            LogDamage = replayed.LogDamage,
        };
    }

    /// <summary>The log's regular attacks with the cards of both minions (from the log's boards, its summons, else the capture).</summary>
    private static List<FightAttack> Attacks(CombatTranscript transcript, SavedFight fight)
    {
        var cards = new Dictionary<int, (string Card, bool Opponent)>();
        foreach (var m in fight.Ours.Minions)
        {
            cards.TryAdd(m.EntityId, (m.CardId, false));
        }

        foreach (var m in fight.Theirs.Minions)
        {
            cards.TryAdd(m.EntityId, (m.CardId, true));
        }

        // The log's own ids come first: a golden minion's card as logged, a minion summoned during the fight.
        foreach (var board in transcript.Boards)
        {
            foreach (var m in board.Ours)
            {
                cards[m.Entity] = (m.Card, false);
            }

            foreach (var m in board.Theirs)
            {
                cards[m.Entity] = (m.Card, true);
            }
        }

        foreach (var e in transcript.Events)
        {
            if (e is { Kind: CombatEventKind.Summon, Card: { } card })
            {
                cards.TryAdd(e.Entity, (card, e.Opponent));
            }
        }

        var attacks = new List<FightAttack>();
        foreach (var e in transcript.Events)
        {
            if (e is not { Kind: CombatEventKind.Attack, Value: 0 })
            {
                continue;
            }

            var (attacker, opponent) = cards.TryGetValue(e.Entity, out var a) ? a : (string.Empty, false);
            var defender = cards.TryGetValue(e.Other, out var d) ? d.Card : string.Empty;
            attacks.Add(new FightAttack(attacks.Count + 1, attacker, opponent, defender));
        }

        return attacks;
    }
}
