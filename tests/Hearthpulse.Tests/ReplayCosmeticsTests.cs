using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Replay;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

public sealed class ReplayCosmeticsTests
{
    [Fact]
    public void The_last_positive_choice_in_each_combat_survives_the_clear_between_combats()
    {
        var (game, recorder, tracker) = Play([.. Setup, Game("BACON_BARTENDER_CARD_ID", 131115),
            Game("TURN", 2), Game("BOARD_VISUAL_STATE", 2), Game("BACON_IN_COMBAT_PHASE", 1),
            Game("BACON_CHOSEN_BOARD_SKIN_ID", 40), Game("BACON_CHOSEN_BOARD_SKIN_ID", 4),
            Game("BOARD_VISUAL_STATE", 1), Game("TURN", 3), Game("BACON_IN_COMBAT_PHASE", 0),
            Game("TURN", 4), Game("BOARD_VISUAL_STATE", 2), Game("BACON_IN_COMBAT_PHASE", 1),
            Game("BACON_CHOSEN_BOARD_SKIN_ID", 0), Game("BACON_CHOSEN_BOARD_SKIN_ID", 46),
            Game("BACON_CHOSEN_BOARD_SKIN_ID", 0),
        ]);
        var summary = ReplayCapture.Summary(new GameRecord { Key = "skins", Mode = "Battlegrounds" }, recorder.Battlegrounds, tracker, game);
        var text = recorder.Battlegrounds.Text(new ReplayHeader { Summary = summary }, new BattlegroundsReplayData());
        Assert.StartsWith("HPR4\n", text, StringComparison.Ordinal);
        var upload = ReplayUpload.Prepare(text, CardDb.Empty);
        Assert.NotNull(upload);
        var saved = ReplayFile.Read(upload)!.Value.Header.Summary!;
        Assert.Equal(4, saved.BoardSkinId);
        Assert.Equal(131115, saved.BartenderDbfId);
        Assert.Equal([new ReplayBoardSkin(1, 4), new ReplayBoardSkin(2, 46)], saved.BoardSkins);
    }

    [Fact]
    public void Only_game_identifiers_and_ordered_combat_choices_survive_import()
    {
        var header = new ReplayHeader
        {
            Summary = new ReplaySummary
            {
                Mode = "Battlegrounds", BoardSkinId = -1, BartenderDbfId = int.MaxValue, BartenderCardId = "Player_Tag",
                BoardSkins = [new(1, 4), null!, new(1, 25), new(2, -1), new(3, 40), new(1, 46), new(1000, 3)],
            },
        };
        var upload = ReplayUpload.Prepare(ReplayFile.WriteBattlegrounds(header, new BattlegroundsReplayData(), ["T 1 0"]), CardDb.Empty);
        Assert.NotNull(upload);
        var saved = ReplayFile.Read(upload)!.Value.Header.Summary!;
        Assert.Null(saved.BoardSkinId);
        Assert.Null(saved.BartenderCardId);
        Assert.Null(saved.BartenderDbfId);
        Assert.Equal([new ReplayBoardSkin(1, 46), new ReplayBoardSkin(3, 40)], saved.BoardSkins);
    }
}
