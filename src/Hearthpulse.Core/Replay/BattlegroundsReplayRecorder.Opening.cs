using Hearthpulse.Core.Power;

namespace Hearthpulse.Core.Replay;

public sealed partial class BattlegroundsReplayRecorder
{
    // The client can identify a Duos fighter after the first attack or during the handoff.
    // Preserve public summons and deaths in their original steps. A fighter signal may change
    // their side. Neither a visible attack nor its side identifies the owner of a private hand.
    private readonly Dictionary<int, Shown> _openingMinions = new();
    private readonly HashSet<string> _openingLines = new(ReferenceEqualityComparer.Instance);
    private int _openingStart;
    private bool _ownAttackSeen;
    private int _combatBlockBase;

    // An attack by a known tavern minion identifies its own board. Any later summons
    // from that board's effects also belong to that leg, even after the attacker dies.
    private void NoteOwnAttack(Entity attacker)
    {
        if (!_ourCards.ContainsKey(attacker.Id)) return;
        _ownAttackSeen = true;
        ClearOpeningBoard();
    }

    private bool FromOurAttack(GameState game)
    {
        if (!_ownAttackSeen) return false;
        // A tavern PLAY can be missing its BLOCK_END. Only blocks opened in this
        // combat, above the latest known top level, can identify a summon.
        var first = Math.Max(_base, _combatBlockBase);
        for (var i = game.OpenBlocks.Count - 1; i >= first; i--)
        {
            if (game.OpenBlocks[i].Source is { IsMinion: true } source && _ourCards.ContainsKey(source.Id)) return true;
        }

        return false;
    }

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
