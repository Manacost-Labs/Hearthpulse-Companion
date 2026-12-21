using Hearthpulse.Core.Power;

namespace Hearthpulse.Core.Replay;

public sealed partial class BattlegroundsReplayRecorder
{
    private readonly List<ReplayBoardSkin> _boardSkins = new();

    internal IReadOnlyList<ReplayBoardSkin> BoardSkins => _boardSkins;

    // Real logs clear the tag and set it again just after BACON_IN_COMBAT_PHASE. A clear never selects a skin.
    private void NoteBoard(GameState game)
    {
        if (!_combat || game.BattlegroundsTurn is not (> 0 and <= 999)
            || game.GameEntity?.GetInt(GameTag.BaconBoardSkin) is not (> 0 and < 10_000_000 and var id))
        {
            return;
        }

        var board = new ReplayBoardSkin(game.BattlegroundsTurn, id);
        if (_boardSkins.Count > 0 && _boardSkins[^1].Turn == board.Turn)
        {
            _boardSkins[^1] = board;
        }
        else if (_boardSkins.Count < 200 && (_boardSkins.Count == 0 || _boardSkins[^1].Turn < board.Turn))
        {
            _boardSkins.Add(board);
        }
    }
}
