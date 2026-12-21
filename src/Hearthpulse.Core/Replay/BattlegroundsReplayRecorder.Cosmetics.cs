using Hearthpulse.Core.Power;

namespace Hearthpulse.Core.Replay;

public sealed partial class BattlegroundsReplayRecorder
{
    /// <summary>A hero's favorite finisher, the strike that ends a combat it wins (BATTLEGROUNDS_FAVORITE_FINISHER, 2348).</summary>
    internal const string Finisher = "BATTLEGROUNDS_FAVORITE_FINISHER";

    private readonly List<ReplayBoardSkin> _boardSkins = new();
    private readonly List<ReplayFinisher> _finishers = new();

    internal IReadOnlyList<ReplayBoardSkin> BoardSkins => _boardSkins;

    internal IReadOnlyList<ReplayFinisher> Finishers => _finishers;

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

    // The combat copy of a hero has its player's finisher from its creation and loses it after the strike.
    private void NoteFinisher(GameState game, Entity hero)
    {
        if (game.BattlegroundsTurn is not (> 0 and <= 999) || hero.GetInt(Finisher) is not (> 0 and < 10_000_000 and var id))
        {
            return;
        }

        var finisher = new ReplayFinisher(game.BattlegroundsTurn, id);
        if (_finishers.Count > 0 && _finishers[^1].Turn == finisher.Turn)
        {
            _finishers[^1] = finisher;
        }
        else if (_finishers.Count < 200 && (_finishers.Count == 0 || _finishers[^1].Turn < finisher.Turn))
        {
            _finishers.Add(finisher);
        }
    }
}
