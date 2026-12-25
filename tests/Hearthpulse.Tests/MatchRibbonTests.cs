using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Match;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

/// <summary>The match page's head and its ribbon of turns: what each turn shows, where it leads, which one is on screen.</summary>
public sealed class MatchRibbonTests : IDisposable
{
    private readonly string _folder = TestDataFolder.Scratch("hp-match-ribbon");
    private readonly ReplayStore _store;

    public MatchRibbonTests() => _store = new ReplayStore(Path.Combine(_folder, "replays"));

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestDataFolder.TryDelete(_folder);
    }

    private MatchViewModel Opened(MatchPage page)
    {
        Directory.CreateDirectory(_folder);
        var main = new MainViewModel(TestHistory.At(Path.Combine(_folder, "h.db")), new AppSettings(), TestDataFolder.App) { Background = BackgroundWork.Inline };
        var model = new MatchViewModel(main);
        model.Show(page);
        return model;
    }

    private MatchPage Battlegrounds()
    {
        var (game, recorder, tracker) = Play(Game5th());
        var record = new GameRecord
        {
            Key = "20261023123000|me#1234|GT_BATTLEGROUNDS",
            StartedAt = new DateTime(2026, 10, 23, 12, 30, 0),
            EndedAt = new DateTime(2026, 10, 23, 12, 45, 0),
            Mode = "Battlegrounds",
            GameType = "GT_BATTLEGROUNDS",
            PlayerName = "Me#1234",
            HeroCardId = "TB_BaconShop_HERO_50",
            Result = "Loss",
            Placement = 5,
            Turns = 2,
        };
        return MatchPage.Load(ReplayCapture.Attach(record, game, recorder, tracker, _store), _store, CardDb.Empty, null);
    }

    private MatchPage Constructed()
    {
        var game = MatchTimelineTests.Game(null);
        return MatchPage.Load(game with { Replay = _store.Save(game.Key, ReplayFile.Write(new ReplayHeader(), MatchTimelineTests.Events)) }, _store, CardDb.Empty, null);
    }

    [Fact]
    public void A_battlegrounds_turn_shows_its_opponent_and_the_damage_and_opens_its_combat()
    {
        var page = Battlegrounds();
        Assert.Equal(["1", "2"], page.Ribbon.Select(t => t.Label));
        Assert.All(page.Ribbon, t => Assert.Equal(MatchStepKind.CombatStart, page.BattlegroundsStep(t.Frame)!.Kind));
        for (var i = 0; i < page.Ribbon.Count; i++)
        {
            var (turn, round) = (page.Ribbon[i], page.Rounds[i]);
            Assert.Equal((round.OpponentHeroCardId, round.ResultKey), (turn.CardId, turn.ResultKey));
            Assert.StartsWith(round.ResultKey == "Win" ? "+" : round.ResultKey == "Loss" ? "−" : round.ResultKey == "Tie" ? round.Result : string.Empty, turn.Swing, StringComparison.Ordinal);
            Assert.Contains(round.Title, turn.Tip, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_constructed_turn_shows_the_card_played_by_its_own_player()
    {
        var page = Constructed();
        Assert.Equal(page.Turns.Select(t => (t.Label, t.FirstFrame, t.Local)), page.Ribbon.Select(t => (t.Label, t.Frame, t.Local)));
        foreach (var turn in page.Ribbon.Where(t => t.CardId is not null))
        {
            var side = turn.Local ? ReplayPlayer.Local : ReplayPlayer.Opponent;
            Assert.Contains(page.Replay!.Frames.Skip(turn.FirstFrame).Take(turn.LastFrame - turn.FirstFrame + 1),
                f => f.Action.Kind == ReplayActionKind.Play && f.Action.Player == side && f.Action.CardId == turn.CardId);
        }

        Assert.Contains(page.Ribbon, t => t.CardId is not null);
    }

    [Fact]
    public void The_turn_on_screen_is_the_only_current_one_and_a_click_goes_to_it()
    {
        var model = Opened(Battlegrounds());
        var last = model.Ribbon[^1];
        model.GoFrame.Execute(last);
        Assert.Equal(last.Frame, model.BgTable!.Index);
        Assert.Same(last, Assert.Single(model.Ribbon, t => t.Current));

        model.GoFrame.Execute(model.Ribbon[0]);
        Assert.Same(model.Ribbon[0], Assert.Single(model.Ribbon, t => t.Current));
    }

    [Fact]
    public void The_head_gives_the_place_or_the_result_and_the_games_facts()
    {
        var bg = Opened(Battlegrounds());
        Assert.Equal((MainViewModel.Ordinal(5), true), (bg.Stage!.Place, bg.Stage.IsPlace));
        Assert.Contains(Loc.P("Main.Game.Turns", 2), bg.StageCaption, StringComparison.Ordinal);
        Assert.False(bg.ShowStageTable);

        var constructed = Opened(Constructed());
        Assert.False(constructed.Stage!.IsPlace);
        Assert.Contains(constructed.Header!.Opponent.Name, constructed.StageDetails, StringComparison.Ordinal);
        Assert.False(constructed.ShowBackToTable);
    }
}
