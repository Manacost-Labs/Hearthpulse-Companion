using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Main.Share;
#else
using Hearthpulse.UI.Main.Share;
#endif

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>
/// The final board picture (owner, 2026-12-21), opened from the match page's header: the board a Battlegrounds game saved
/// (<see cref="GameRecord.FinalBoard"/>, what My Stats shows as its final board: stats, golden, keywords) with the hero,
/// the place, the rating change, the mode and the date.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The most minions a board holds.</summary>
    private const int BoardSize = 7;

    /// <summary>The share window of a Battlegrounds game's final board; null for another game or one without a saved board.</summary>
    public ShareViewModel? BoardShare(GameRecord? game)
    {
        if (game is not { IsBattlegrounds: true } || BoardPicture(game, _cards) is not { Minions.Count: > 0 } card)
        {
            return null;
        }

        // No BattleTag (owner, 2026-12-21): without one the switch stays hidden and the footer has only the site.
        var day = game.StartedAt == DateTime.MinValue ? DateTime.Now : game.StartedAt;
        return new ShareViewModel(ShareKind.Board, card, card.Title, Loc.F("Growth.Board.FileName", day), Settings, battleTag: null);
    }

    /// <summary>
    /// The picture of a Battlegrounds game: its saved final board in board order (at most seven), the place among eight
    /// (Duos: four teams) in the result's colour, and the rating change when both ratings were read.
    /// </summary>
    internal static BoardPictureCard BoardPicture(GameRecord game, CardDb cards)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(cards);
        var duos = game.Mode == "Duos";
        var stats = new List<ShareStat>();
        if (game.Placement > 0)
        {
            // A place in the top half counts as a win, as the History row's result does.
            var top = duos ? 2 : 4;
            stats.Add(new ShareStat(Loc.T("Growth.Board.Place"), Number(game.Placement), Loc.F("Growth.Board.PlaceOf", duos ? 4 : 8), game.Placement <= top ? 1 : -1));
        }

        if (game.RatingBefore is > 0 and var before && game.RatingAfter is > 0 and var after)
        {
            stats.Add(new ShareStat(Loc.T("Growth.Recap.Mmr"), Signed(after - before), Loc.F("Widgets.Ladder.Ranks", Number(before), Number(after)), Math.Sign(after - before)));
        }

        var minions = BattlegroundsStats.FinalBoard(game)
            .Take(BoardSize)
            .Select(m => MinionFaces.Build(cards, m.CardId, m.Attack, m.Health, m.Golden, m.Marks))
            .ToList();
        return new BoardPictureCard(
            Loc.T("Growth.Board.Title"),
            game.StartedAt == DateTime.MinValue ? string.Empty : Loc.F("Growth.Board.When", game.StartedAt),
            game.HeroCardId,
            game.HeroCardId.Length > 0 ? cards.NameOf(game.HeroCardId) : string.Empty,
            Loc.T(duos ? "Growth.Board.Duos" : "Growth.Board.Solo"),
            stats,
            minions);
    }
}
