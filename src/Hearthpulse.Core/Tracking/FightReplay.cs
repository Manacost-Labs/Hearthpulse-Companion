using System.Globalization;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Battlegrounds.Effects;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Core.Tracking;

/// <summary>What part of the engine a replay's divergence points at.</summary>
public enum ReplayCategory
{
    /// <summary>The sim's attacker (or number of attacks) is not the log's.</summary>
    AttackerOrder,

    /// <summary>The log's defender was not a target the sim allowed.</summary>
    Target,

    /// <summary>Health differs and the log shows damage (or nothing) on the minion.</summary>
    Damage,

    /// <summary>A keyword differs.</summary>
    Keyword,

    /// <summary>A minion died in one and not in the other.</summary>
    DeathOrder,

    /// <summary>A minion was summoned in one and not in the other, or stands elsewhere.</summary>
    SummonPosition,

    /// <summary>Stats differ and the log changed them outside any triggered effect.</summary>
    Aura,

    /// <summary>Stats differ and a triggered effect of the log changed them, or a decision of an effect is not the log's.</summary>
    Trigger,

    /// <summary>Anything else (an engine error, a hidden value).</summary>
    Other,
}

/// <summary>
/// The first place a replayed fight left the log: after <see cref="Attack"/> regular attacks (0 = before the first),
/// the minion (log entity and card), the field, what the log had and what the sim had, the effects around it and the
/// engine rule it points at.
/// </summary>
public sealed record Divergence(int Attack, int Entity, string Card, string Field, string Expected, string Actual,
                                ReplayCategory Category, IReadOnlyList<string> Effects)
{
    /// <summary>
    /// The card of the sim's minion at the divergence (its attacker when the log's attacked, the minion whose stats
    /// differ); empty when the sim had none there.
    /// </summary>
    public string SimCard { get; init; } = string.Empty;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"after attack {Attack}: {Category} {Field} of {(Card.Length > 0 ? Card : "-")}#{Entity}: log {Expected}, sim {Actual}{(Effects.Count > 0 ? " | effects: " + string.Join(", ", Effects) : string.Empty)}");
}

/// <summary>
/// A replayed fight: regular attacks in the log and how many the sim made before it stopped, whether the transcript
/// reached the fight's end, and the first divergence (null: the sim followed the log to the end).
/// </summary>
internal sealed record ReplayedFight(string Key, int Turn, string Result, int LogAttacks, int Attacks, bool Complete, string Ending, Divergence? First)
{
    /// <summary>
    /// The replayed fight's result (Win, Tie, Loss from the player's side) and the hero damage it gives by
    /// <see cref="DamageRules"/>; empty when the replay stopped early. A clean replay whose result and damage are the
    /// log's is consistent with the recorded decisions. It can still depend on estimates or miss an effect that
    /// did not affect these boards.
    /// </summary>
    public string SimResult { get; init; } = string.Empty;

    /// <summary>Hero damage of the replayed fight (to the loser), -1 when unknown.</summary>
    public int SimDamage { get; init; } = -1;

    /// <summary>Hero damage the log recorded for the fight (to the loser).</summary>
    public int LogDamage { get; init; }

    /// <summary>The random decisions the log made in this fight: kind, number of candidates, index picked.</summary>
    public IReadOnlyList<(ChoiceKind Kind, int Count, int Pick)> Decisions { get; init; } = [];

    /// <summary>Inputs still estimated after applying what the completed log revealed.</summary>
    public IReadOnlyList<string> Estimates { get; init; } = [];

    /// <summary>Effects or inputs flagged by the engine on either board, even if they did not affect the result.</summary>
    public int? Unsimulated { get; init; }

    public string InputGroup => Unsimulated is null ? "unchecked" : Estimates.Count > 0 ? "estimated" : Unsimulated > 0 ? "unresolved" : "strict";

    /// <summary>The replay gave the log's result and, for a decided fight, its hero damage.</summary>
    public bool OutcomeMatches => SimResult == Result && (Result == "Tie" || SimDamage == LogDamage);

    /// <summary>Replayed to the end of a complete transcript without a divergence.</summary>
    public bool Clean => Complete && First is null;
}

/// <summary>
/// Replays one real Battlegrounds fight through the engine: the captured boards fight once, every decision answered
/// from the fight's transcript (<see cref="TranscriptChooser"/>), the boards compared with the log's before every regular
/// attack and at the end. Bench <c>simreplay</c> runs it over many fights (docs/bg-combat-sim.md); a game's "Rounds" tab
/// runs it for one fight on the player's request ("fight step by step").
/// </summary>
internal static class FightReplay
{
    /// <summary>Replays <paramref name="fight"/>; a fight without a transcript gives null.</summary>
    public static ReplayedFight? Replay(string key, SavedFight fight, CardDb cards, EffectRegistry? effects = null, bool includeInputs = false)
    {
        if (fight.Transcript is not { } transcript)
        {
            return null;
        }

        var chooser = new TranscriptChooser(transcript, cards);
        var recorder = new RecordingChooser(chooser);
        Divergence? first;
        FightResult? result = null;
        var ours = SimInputs.PostGame(fight.Ours);
        var theirs = SimInputs.PostGame(fight.Theirs);
        try
        {
            result = CombatSimulator.RunSingle(ours, theirs, fight.OursFirst, recorder, effects ?? EffectRegistry.Default, trace: false,
                fight.FirstAttackerEntityId);
            first = chooser.Finish();
        }
        catch (ReplayDivergenceException ex)
        {
            first = ex.Divergence;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NullReferenceException or IndexOutOfRangeException
                                       or KeyNotFoundException)
        {
            first = new Divergence(chooser.Attacks, 0, string.Empty, "engine", "no error", $"{ex.GetType().Name}: {ex.Message}", ReplayCategory.Other, []);
        }

        var replayed = new ReplayedFight(key, fight.Turn, fight.Result, transcript.RegularAttacks, chooser.Attacks, transcript.Complete, transcript.Ending, first)
        {
            LogDamage = fight.Result switch { "Win" => fight.DamageDealt, "Loss" => fight.DamageTaken, _ => 0 },
            Decisions = recorder.Decisions,
        };
        if (includeInputs)
        {
            // Only the calibration report inspects unresolved inputs. Opening a round needs the replay alone.
            replayed = replayed with
            {
                Estimates = CombatSimulator.ExplainEstimates(ours, false).Concat(CombatSimulator.ExplainEstimates(theirs, true))
                    .Select(e => e.Input).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                Unsimulated = CombatSimulator.Explain(ours, false, effects).Count + CombatSimulator.Explain(theirs, true, effects).Count,
            };
        }

        if (result is null)
        {
            return replayed;
        }

        var (simResult, simDamage) = result.Outcome switch
        {
            > 0 => ("Win", DamageRules.Taken(DamageRules.Damage(ours.TavernTier, result.Ours.Select(m => m.TechLevel), fight.DamageCap), theirs.Health,
                DamageRules.HasIceBlock(theirs))),
            < 0 => ("Loss", DamageRules.Taken(DamageRules.Damage(theirs.TavernTier, result.Theirs.Select(m => m.TechLevel), fight.DamageCap), ours.Health,
                DamageRules.HasIceBlock(ours))),
            _ => ("Tie", 0),
        };
        return replayed with { SimResult = simResult, SimDamage = simDamage };
    }
}

/// <summary>Passes every decision to the transcript's chooser and keeps what it picked (Bench <c>SimReplay.DecisionCheck</c>).</summary>
internal sealed class RecordingChooser(ICombatChooser inner) : ICombatChooser
{
    private readonly List<(ChoiceKind Kind, int Count, int Pick)> _decisions = [];

    public IReadOnlyList<(ChoiceKind Kind, int Count, int Pick)> Decisions => _decisions;

    public int Choose(Fight fight, in CombatChoice choice)
    {
        var pick = inner.Choose(fight, choice);
        _decisions.Add((choice.Kind, choice.Count, pick));
        return pick;
    }

    public void OnAttack(Fight fight, Unit attacker, Unit target, bool nested) => inner.OnAttack(fight, attacker, target, nested);

    public void OnSummon(Fight fight, Unit unit) => inner.OnSummon(fight, unit);
}

/// <summary>Stops a replay at its first divergence, or (null) where an incomplete transcript ends.</summary>
internal sealed class ReplayDivergenceException(Divergence? divergence) : Exception(divergence?.ToString() ?? "the transcript ends here")
{
    public Divergence? Divergence { get; } = divergence;
}
