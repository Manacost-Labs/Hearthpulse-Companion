using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Main.Share;
#else
using Hearthpulse.UI.Main.Share;
#endif

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>
/// The match page's pictures: "Deck image" (proposal C1: the player's own deck of the game, from its code) and the
/// header's "Board" (owner, 2026-12-21: a Battlegrounds game's final board).
/// </summary>
public sealed partial class MatchViewModel
{
    /// <summary>The game is not Battlegrounds and its deck has a code.</summary>
    public bool CanShareDeck => _page?.Game is { IsBattlegrounds: false, DeckCode.Length: > 0 };

    /// <summary>The share window of the game's deck picture; null without a code.</summary>
    public ShareViewModel? DeckShare() =>
        _page?.Game is { IsBattlegrounds: false } game ? _owner.DeckShare(game.DeckCode, game.DeckName, game.PlayerClass) : null;

    /// <summary>A Battlegrounds game whose history row kept its final board (a game opened from its file alone has none).</summary>
    public bool CanShareBoard => BoardGame is not null;

    public string ShareBoardTip => CanShareBoard ? Loc.T("Match.Tool.BoardTip")
        : Loc.T(_page?.Game is { IsBattlegrounds: false } ? "Match.Tool.BoardConstructed" : "Match.Tool.BoardNone");

    /// <summary>The share window of the game's final board; null without one.</summary>
    public ShareViewModel? BoardShare() => _owner.BoardShare(BoardGame);

    private GameRecord? BoardGame =>
        _page?.Game is { IsBattlegrounds: true } game && BattlegroundsStats.FinalBoard(game).Count > 0 ? game : null;
}
