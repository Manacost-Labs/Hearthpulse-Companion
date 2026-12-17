using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// The card lists reach the site from both ways a game is queued: a game that just ended (the live Battlegrounds picks,
/// the Arena run's deck through card data) and "Send past games" (the history's mulligan and opponent cards).
/// </summary>
public sealed partial class ProfileUploadTests
{
    [Fact]
    public async Task A_battlegrounds_game_that_just_ended_sends_its_live_picks_and_a_backfill_none()
    {
        var game = Saved(new GameRecord
        {
            Key = $"{_now.AddMinutes(-20):yyyyMMddHHmmss}|Secret#1234|GT_BATTLEGROUNDS",
            StartedAt = _now.AddMinutes(-20),
            EndedAt = _now,
            Mode = "Battlegrounds",
            GameType = "GT_BATTLEGROUNDS",
            HeroCardId = "BG20_HERO_242",
            Placement = 4,
            Result = "Loss",
        });
        var details = new BgGameDetails(12, 5, 0, null, ["BEAST"], [], [], [], [], [])
        {
            Choices = [new BgChoice(3, "discover", "BG_SOURCE", ["BG_MIN_1", "BG_MIN_2", "BG_MIN_3"], ["BG_MIN_3"])],
        };
        var uploader = Uploader();

        uploader.OnGameFinished(Outcome(game) with { Details = details });
        await uploader.PassAsync(CancellationToken.None);

        var offer = Assert.Single(Assert.Single(Assert.Single(_site.Requests).Events)["payload"]!["offers"]!.AsArray())!;
        Assert.Equal((3, "discover", "BG_MIN_3"), ((int)offer["turn"]!, (string)offer["kind"]!, (string)offer["picked"]!));

        // The history keeps no picks: a backfill after a reinstall sends the same id without them (the site keeps the first).
        File.Delete(QueuePath);
        File.Delete(QueuePath + ".settled");
        var reinstalled = Uploader();
        Assert.True(reinstalled.StartBackfill());
        await reinstalled.PassAsync(CancellationToken.None);
        Assert.False(_site.Requests[^1].Events.Single()["payload"]!.AsObject().ContainsKey("offers"));
    }

    [Fact]
    public async Task Past_constructed_games_go_with_their_saved_mulligan_and_opponent_cards()
    {
        var game = Saved(Ranked() with
        {
            Mulligan = """{"offered":["CORE_CS2_029","TOY_377","VAC_321"],"replaced":["TOY_377"],"received":["CORE_EX1_012"]}""",
            OpponentCards = """[{"id":"CORE_CS2_108","turn":2}]""",
            CardsDrawn = """[{"id":"CORE_EX1_012","turn":0}]""",
        });
        var uploader = Uploader();

        Assert.True(uploader.StartBackfill());
        await uploader.PassAsync(CancellationToken.None);

        // The history's page for the upload reads both columns (not the draws and plays).
        var payload = Assert.Single(Assert.Single(_site.Requests).Events)["payload"]!;
        Assert.Equal(["CORE_CS2_029", "VAC_321", "CORE_EX1_012"], payload["playerMulligan"]!["after"]!.AsArray().Select(n => (string)n!));
        Assert.Equal(["CORE_CS2_108"], payload["opponentDeck"]!["observedCards"]!.AsArray().Select(n => (string)n!));
        Assert.Null(_history.PageForUpload(0, 10).Single(g => g.Key == game.Key).CardsDrawn);
    }

    [Fact]
    public async Task An_arena_run_score_carries_the_final_deck_through_card_data()
    {
        var start = new DateTime(2026, 10, 22, 18, 0, 0, DateTimeKind.Utc);
        var code = ProfileEventsCardListsTests.DeckCode(671, singles: [10, 11], doubles: [12]);
        var game = Saved(new GameRecord
        {
            Key = $"{start:yyyyMMddHHmmss}|Secret#1234|GT_ARENA",
            StartedAt = start,
            EndedAt = start.AddMinutes(10),
            Mode = "Arena",
            GameType = "GT_ARENA",
            PlayerClass = "PALADIN",
            OpponentClass = "ROGUE",
            Result = "Win",
            DeckId = 9,
            DeckCode = code,
        });
        var uploader = Uploader();
        uploader.CardIdOfDbf = dbf => $"CARD_{dbf}";

        uploader.OnGameFinished(Outcome(game));
        await uploader.PassAsync(CancellationToken.None);

        var run = Assert.Single(_site.Requests).Events.Single(e => (string)e["type"]! == ProfileEvents.ArenaRun);
        Assert.Equal(["CARD_10", "CARD_11", "CARD_12", "CARD_12"], run["payload"]!["finalDeckCardIds"]!.AsArray().Select(n => (string)n!));
    }
}
