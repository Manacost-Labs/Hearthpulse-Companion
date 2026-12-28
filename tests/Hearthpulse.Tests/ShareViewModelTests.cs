using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Share;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Share;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>The sharing features' view models (TASK-2026-11-07-growth-app), shared by both UIs.</summary>
[Collection(nameof(GlobalLanguage))]
public sealed class ShareViewModelTests
{
    private static readonly DateTime Start = new(2026, 11, 6, 18, 0, 0);

    private static int _key;

    public ShareViewModelTests() => Loc.Instance.SetLanguage(Loc.English);

    private static GameRecord Game(int minutes, string result, string mode = "Ranked") => new()
    {
        Key = "v" + Interlocked.Increment(ref _key),
        StartedAt = Start.AddMinutes(minutes),
        EndedAt = Start.AddMinutes(minutes + 8),
        Mode = mode,
        GameType = mode == "Battlegrounds" ? "GT_BATTLEGROUNDS" : "GT_RANKED",
        Format = mode == "Ranked" ? LadderSession.Standard : string.Empty,
        Result = result,
        PlayerClass = "PALADIN",
        OpponentClass = "SHAMAN",
        PlayerName = "Streamer#1234",
    };

    [Fact]
    public void A_picture_has_no_name_until_the_player_shows_the_battletag()
    {
        var settings = new AppSettings();
        var share = new ShareViewModel(ShareKind.SessionRecap, new SessionRecapCard(string.Empty, [], "empty"), "t", "f", settings, "Streamer#1234");

        Assert.True(share.CanSign);
        Assert.False(share.ShowBattleTag);
        Assert.Equal(string.Empty, share.BattleTag);

        share.ShowBattleTag = true;
        Assert.True(settings.ShareShowBattleTag);
        Assert.Equal("Streamer", share.BattleTag);

        var unsigned = new ShareViewModel(ShareKind.SessionRecap, new SessionRecapCard(string.Empty, [], "empty"), "t", "f", settings, "  ");
        Assert.False(unsigned.CanSign);
        Assert.False(unsigned.ShowBattleTag);
        Assert.Equal(string.Empty, unsigned.BattleTag);
    }

    [Fact]
    public void The_share_window_says_what_happened_and_switches_the_deck_layout()
    {
        var share = new ShareViewModel(ShareKind.Deck, new object(), "t", "f", new AppSettings(), null);

        Assert.True(share.HasLayouts);
        Assert.True(share.List);
        share.Cover = true;
        Assert.False(share.List);

        share.Copied(false);
        Assert.True(share.StatusIsError);
        Assert.Equal(Loc.T("Growth.Share.CopyFailed"), share.Status);
        share.Saved(@"C:\pics\deck.png");
        Assert.False(share.StatusIsError);
        Assert.Equal(Loc.F("Growth.Share.Saved", @"C:\pics\deck.png"), share.Status);
        share.Saved(null);
        Assert.True(share.StatusIsError);
    }

    [Fact]
    public void The_recap_card_puts_the_rank_now_first_and_the_rating_change_as_the_value()
    {
        GameRecord[] games =
        [
            Game(0, "Win") with { RankStarLevel = 40, DeckName = "Aggro" },
            Game(10, "Win") with { RankStarLevel = 41, DeckName = "Aggro" },
            Game(20, "Win") with { RankStarLevel = 42, DeckName = "Aggro" },
            Game(30, "Loss", "Battlegrounds") with { Placement = 6, RatingBefore = 6000, RatingAfter = 5960, HeroCardId = "H" },
        ];
        var card = MainViewModel.RecapCard(SessionRecap.Build(games, TimeSpan.FromHours(2)), id => id == "H" ? "Hero" : id);

        Assert.Equal(2, card.Sections.Count);
        var ranked = card.Sections[0];
        Assert.Equal(Loc.F("Growth.Recap.Ranked", Loc.T("Widgets.Ladder.Standard")), ranked.Title);
        Assert.Equal("HERO_04", ranked.HeroCardId);
        var rank = ranked.Stats.Single(s => s.Label == Loc.T("Growth.Recap.Rank"));
        Assert.Equal(new LadderRank(42, null).Display, rank.Value);
        Assert.Equal(1, rank.Sign);
        Assert.Contains(new LadderRank(40, null).Display, rank.Detail, StringComparison.Ordinal);
        Assert.Contains(ranked.Stats, s => s.Label == Loc.T("Growth.Recap.Streak") && s.Value == "3");

        var bg = card.Sections[1];
        Assert.Equal("H", bg.HeroCardId);
        var rating = bg.Stats.Single(s => s.Label == Loc.T("Growth.Recap.Mmr"));
        Assert.Equal("−40", rating.Value);
        Assert.Equal(-1, rating.Sign);
        Assert.Equal([new SharePlace("6", false)], bg.Places);
    }

    [Fact]
    public void An_arena_recap_shows_the_gold_with_the_rest_under_it()
    {
        var recap = new SessionRecapData(Start, Start.AddHours(1), [], [], [new ArenaRecap("MAGE", 7, 3, true, new ArenaRewards(150, 40, 1, 0, 0))]);

        var arena = Assert.Single(MainViewModel.RecapCard(recap, id => id).Sections);

        Assert.Equal("HERO_08", arena.HeroCardId);
        Assert.Equal(Loc.F("Growth.Recap.Gold", 150), arena.Stats[1].Value);
        Assert.DoesNotContain("150", arena.Stats[1].Detail, StringComparison.Ordinal);
        Assert.Equal(Loc.T("Growth.Recap.RunFinished"), arena.Stats[0].Detail);
    }

    [Fact]
    public void The_session_window_line_reads_rank_rating_and_nothing_yet()
    {
        var ranked = StreamSessionLine.Of(new StreamSessionView(StreamSessionKind.Ranked, Start, LadderSession.Wild, new WinLoss(3, 2, 1), new LadderRank(40, null), new LadderRank(42, null), null, null, [], 3));
        Assert.Equal(new LadderRank(42, null).Display, ranked.Value);
        Assert.Equal(1, ranked.ChangeValue);
        Assert.Equal(Loc.F("Widgets.Ladder.Record", 2, 1), ranked.Record);
        Assert.Contains(Loc.T("Widgets.Ladder.Wild"), ranked.Title, StringComparison.Ordinal);

        var bg = StreamSessionLine.Of(new StreamSessionView(StreamSessionKind.Battlegrounds, Start, "Duos", WinLoss.Empty, null, null, 5000, 4900, [3], 1));
        Assert.Equal("−100", bg.Change);
        Assert.Equal(-1, bg.ChangeValue);
        Assert.Equal(string.Empty, bg.Record);

        var none = StreamSessionLine.Of(StreamSessionView.None(Start));
        Assert.Equal(Loc.T("Stream.Session.Idle"), none.Value);
    }

    [Fact]
    public void The_session_window_follows_the_snapshot_and_idles_while_off()
    {
        var overlay = new OverlayViewModel();
        var settings = new AppSettings();
        var view = new StreamSessionView(StreamSessionKind.Battlegrounds, Start, "Battlegrounds", WinLoss.Empty, null, null, 6000, 6050, [2, 7], 2);

        overlay.Update(Core.Tracking.LiveSnapshot.Empty with { StreamSession = view }, Core.Cards.CardDb.Empty, settings, null);
        Assert.Equal(StreamWindowState.Shown, overlay.SessionWindowState);
        Assert.Equal(StreamWindowState.Shown, overlay.StreamState("session"));
        Assert.Equal([new PlaceChip(2, true), new PlaceChip(7, false)], overlay.StreamSessionPlaces);
        Assert.True(overlay.HasStreamSessionPlaces);
        Assert.False(overlay.StreamSessionEmpty);

        overlay.Update(Core.Tracking.LiveSnapshot.Empty, Core.Cards.CardDb.Empty, settings, null);
        Assert.Equal(StreamWindowState.Idle, overlay.SessionWindowState);
        Assert.Equal(nameof(OverlayViewModel.SessionWindowState), OverlayViewModel.StreamStateProperty("session"));
    }

    [Fact]
    public async Task Start_a_new_session_keeps_the_time_and_tells_the_host()
    {
        var settings = new AppSettings();
        var model = new MainViewModel(TestHistory.At(Path.Combine(Path.GetTempPath(), $"hp-share-{Guid.NewGuid():N}.db")), settings, TestDataFolder.App);
        var told = 0;
        model.StreamSettingsChanged += () => told++;

        Assert.Equal(string.Empty, model.StreamSessionStartText);
        model.StreamSessionWindow = true;
        model.ResetStreamSession();

        Assert.True(settings.StreamSessionWindow);
        Assert.NotNull(settings.StreamSessionStart);
        Assert.NotEqual(string.Empty, model.StreamSessionStartText);
        Assert.Equal(2, told);
        Assert.Null(model.DeckShare("not a code", "Deck", "MAGE"));
        Assert.True((await model.SessionRecapShareAsync()).Recap!.IsEmpty);
    }
    [Fact]
    public void The_board_picture_keeps_the_saved_board_in_order_with_the_place_and_the_rating_change()
    {
        var game = BoardShareScene.Game(duos: false, minions: 7);

        var card = MainViewModel.BoardPicture(game, CardDb.Empty);

        Assert.Equal(Loc.T("Growth.Board.Title"), card.Title);
        Assert.Equal(Loc.F("Growth.Board.When", game.StartedAt), card.When);
        Assert.Equal(Loc.T("Growth.Board.Solo"), card.Mode);
        Assert.True(card.HasHero);
        Assert.Equal(["BG21_004", "BG20_104", "BG28_583", "BG35_431", "BG26_175", "BG19_010", "BG22_403"], card.Minions.Select(m => m.CardId));
        var golden = card.Minions[3];
        Assert.Equal((92, 106, true), (golden.Attack, golden.Health, golden.Golden));
        Assert.Equal(FaceMarks.MegaWindfury, golden.Marks);
        Assert.Equal(FaceMarks.Taunt | FaceMarks.DivineShield, card.Minions[0].Marks);

        // Second of eight is a top-four place; the rating went from 6,500 to 6,560.
        Assert.Collection(
            card.Stats,
            place => Assert.Equal((Loc.T("Growth.Board.Place"), "2", Loc.F("Growth.Board.PlaceOf", 8), 1), (place.Label, place.Value, place.Detail, place.Sign)),
            rating =>
            {
                Assert.Equal((Loc.T("Growth.Recap.Mmr"), "+60", 1), (rating.Label, rating.Value, rating.Sign));
                Assert.Equal(Loc.F("Widgets.Ladder.Ranks", 6500.ToString("N0", CultureInfo.CurrentCulture), 6560.ToString("N0", CultureInfo.CurrentCulture)), rating.Detail);
            });
    }

    [Fact]
    public void A_duos_board_picture_counts_four_teams_and_says_the_board_is_the_player_s()
    {
        var card = MainViewModel.BoardPicture(BoardShareScene.Game(duos: true, minions: 2), CardDb.Empty);

        Assert.Equal(Loc.T("Growth.Board.Duos"), card.Mode);
        Assert.Equal(["BG21_004", "BG20_104"], card.Minions.Select(m => m.CardId));
        // Third of four teams is out of the top two: the place and the lost rating are both in the loss colour.
        Assert.Equal(("3", Loc.F("Growth.Board.PlaceOf", 4), -1), (card.Stats[0].Value, card.Stats[0].Detail, card.Stats[0].Sign));
        Assert.Equal(("−39", -1), (card.Stats[1].Value, card.Stats[1].Sign));
    }

    [Fact]
    public void The_board_picture_leaves_out_what_the_game_did_not_record()
    {
        // Eight saved minions (a board holds seven), no rating, no place, no hero, no start time.
        var eight = string.Join(",", Enumerable.Range(1, 8).Select(i => $$"""{"id":"BG_{{i}}","atk":{{i}},"hp":{{i}}}"""));
        var game = BoardShareScene.Game(duos: false, minions: 7) with
        {
            FinalBoard = "[" + eight + "]",
            RatingBefore = null,
            RatingAfter = 6500,
            Placement = 0,
            HeroCardId = string.Empty,
            StartedAt = DateTime.MinValue,
        };

        var card = MainViewModel.BoardPicture(game, CardDb.Empty);

        Assert.Equal(7, card.Minions.Count);
        Assert.Equal("BG_7", card.Minions[^1].CardId);
        Assert.Empty(card.Stats);
        Assert.False(card.HasHero);
        Assert.Equal(string.Empty, card.Hero);
        Assert.Equal(string.Empty, card.When);

        var placeOnly = MainViewModel.BoardPicture(game with { Placement = 5 }, CardDb.Empty);
        Assert.Equal(("5", -1), (Assert.Single(placeOnly.Stats).Value, placeOnly.Stats[0].Sign));
    }
}
