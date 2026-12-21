using Hearthpulse.Core.Power;

namespace Hearthpulse.Core.Replay;

public sealed partial class BattlegroundsReplayRecorder
{
    // At the start of a Duos fight the client can show minions before it identifies the fighter.
    // These are public PLAY events. Record them in their original steps, including summons that
    // die before the first attack. Only the side of those specific entries may still change.
    private readonly Dictionary<int, Shown> _openingMinions = new();
    private readonly HashSet<string> _openingLines = new(ReferenceEqualityComparer.Instance);
    private int _openingStart;

    private void RememberOpeningMinion(int entity, Shown minion, string line)
    {
        if (_openingLines.Count == 0) _openingStart = _events.Count;
        _openingMinions[entity] = minion;
        _openingLines.Add(line);
    }

    private void ResolveOpeningBoard(GameState game)
    {
        if (_openingLines.Count == 0) return;
        var partner = game.PartnerFighting;
        if (partner)
        {
            // A trigger or a deaths step may already have flushed part of the opening board.
            for (var i = _openingStart; i < _events.Count; i++)
            {
                if (_openingLines.Contains(_events[i])) _events[i] = PartnerLine(_events[i]);
            }

            for (var i = 0; i < _pending.Count; i++)
            {
                if (_pending[i] is { } line && _openingLines.Contains(line)) _pending[i] = PartnerLine(line);
            }
        }

        foreach (var (id, shown) in _openingMinions)
        {
            if (partner) _partnerCards.Add(id);
            if (_shown.GetValueOrDefault(id) != shown || shown is not { Side: 'L', Zone: "PLAY", Type: "MINION" }) continue;
            if (partner) shown.Side = 'P';
            else _ourCards[id] = (shown.Card, shown.Type);
        }

        ClearOpeningBoard();
    }

    private static string PartnerLine(string line) => line.Replace(" L PLAY ", " P PLAY ", StringComparison.Ordinal);

    private void ClearOpeningBoard()
    {
        _openingLines.Clear();
        _openingMinions.Clear();
    }
}
