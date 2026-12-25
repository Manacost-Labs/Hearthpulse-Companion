using System.Globalization;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Core.Replay;

/// <summary>
/// A turn of the ribbon under the match page's table. Battlegrounds: the opponent met and the damage dealt or taken.
/// Constructed: the dearest card its player played and the damage the other hero took.
/// </summary>
/// <param name="Swing">"+16" dealt, "−16" taken, "Tie", or empty.</param>
/// <param name="ResultKey">Win, Loss, Tie or Unknown: the colour of <paramref name="Swing"/>.</param>
/// <param name="Frame">The step the turn opens: its combat in Battlegrounds, else its first step.</param>
public sealed record MatchRibbonTurn(string Label, string? CardId, string Swing, string ResultKey, bool Local, int Frame, int FirstFrame, int LastFrame, string Tip) : IImmutableView;

public sealed partial class MatchPage
{
    private IReadOnlyList<MatchRibbonTurn>? _ribbon;

    /// <summary>The game's turns in order; empty without steps.</summary>
    public IReadOnlyList<MatchRibbonTurn> Ribbon => _ribbon ??= BgReplay is not null ? BattlegroundsRibbon(BgReplay)
        : Replay is { } replay ? Turns.Select(turn => RibbonTurn(replay, turn)).ToList() : [];

    private List<MatchRibbonTurn> BattlegroundsRibbon(BattlegroundsMatchReplay replay)
    {
        var turns = new List<MatchRibbonTurn>();
        foreach (var round in Rounds)
        {
            var frames = replay.Frames.Where(f => f.Turn == round.Turn && f.Phase is MatchPhase.Shop or MatchPhase.Combat).ToList();
            if (frames.Count == 0)
            {
                continue;
            }

            var combat = CombatFrame(round.Turn);
            turns.Add(new MatchRibbonTurn(round.Turn.ToString(CultureInfo.CurrentCulture), round.OpponentHeroCardId, SwingOf(round), round.ResultKey, Local: true,
                combat >= 0 ? combat : frames[0].Index, frames[0].Index, frames[^1].Index,
                string.Join(" · ", new[] { round.Title, round.OpponentHero, round.Result }.Where(s => s.Length > 0))));
        }

        return turns;
    }

    private string SwingOf(MatchRoundView round)
    {
        var data = Battlegrounds?.Rounds.FirstOrDefault(r => r.Turn == round.Turn);
        return round.ResultKey switch
        {
            "Win" => Swing(data?.DamageDealt ?? 0, "+"),
            "Loss" => Swing(data?.DamageTaken ?? 0, "−"),
            "Tie" => round.Result,
            _ => string.Empty,
        };
    }

    private MatchRibbonTurn RibbonTurn(MatchReplay replay, MatchTurnChip turn)
    {
        var player = turn.Local ? ReplayPlayer.Local : ReplayPlayer.Opponent;
        var card = turn.Mulligan ? null : Enumerable.Range(turn.FirstFrame, turn.LastFrame - turn.FirstFrame + 1).Select(i => replay.Frames[i].Action)
            .Where(a => a.Kind == ReplayActionKind.Play && a.Player == player && a.CardId is not null)
            .MaxBy(a => _cards.Get(a.CardId!)?.Cost ?? 0)?.CardId;
        var other = turn.Local ? ReplayPlayer.Opponent : ReplayPlayer.Local;
        var damage = turn.Mulligan ? 0 : HealthOf(replay, turn.FirstFrame - 1, other) - HealthOf(replay, turn.LastFrame, other);
        var swing = damage > 0 ? Swing(damage, turn.Local ? "+" : "−") : string.Empty;
        return new MatchRibbonTurn(turn.Label, card, swing, swing.Length == 0 ? "Unknown" : turn.Local ? "Win" : "Loss", turn.Local,
            turn.FirstFrame, turn.FirstFrame, turn.LastFrame,
            string.Join(" · ", new[] { turn.Tooltip, card is null ? string.Empty : _cards.NameOf(card), swing.Length == 0 ? string.Empty : Loc.F("Match.Ribbon.Damage", damage) }
                .Where(s => s.Length > 0)));
    }

    private static int HealthOf(MatchReplay replay, int frame, ReplayPlayer player) =>
        replay.Frames[Math.Max(0, frame)].Of(player).Hero is { } hero ? Math.Max(0, hero.Health) + hero.Armor : 0;

    private static string Swing(int damage, string sign) => sign + damage.ToString(CultureInfo.CurrentCulture);
}
