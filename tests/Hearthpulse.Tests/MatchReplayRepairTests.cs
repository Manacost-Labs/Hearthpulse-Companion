using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Replay;

namespace Hearthpulse.Tests;

public sealed class MatchReplayRepairTests
{
    [Theory]
    [InlineData("GT_RANKED", "FT_STANDARD")]
    [InlineData("GT_RANKED", "FT_WILD")]
    [InlineData("GT_RANKED", "FT_TWIST")]
    [InlineData("GT_CASUAL", "FT_STANDARD")]
    [InlineData("GT_VS_FRIEND", "FT_STANDARD")]
    [InlineData("GT_ARENA", "FT_WILD")]
    [InlineData("GT_TAVERNBRAWL", "FT_WILD")]
    public void Live_games_save_a_playable_replay(string mode, string format)
    {
        using var rig = new SessionRig("hp-match-live");
        rig.Play(HistoryStoreBuildTests.Game(255790, gameType: mode).Select(l => l.Replace("FT_STANDARD", format, StringComparison.Ordinal)));
        var game = Assert.Single(rig.History.Recent());
        Assert.Equal(format, game.Format);
        Assert.NotNull(MatchPage.Load(game, rig.Session.Replays, CardDb.Empty, null).Replay);
    }

    [Theory]
    [InlineData("battlegrounds-5th")]
    [InlineData("duos-partner")]
    public void Live_battlegrounds_games_save_a_playable_replay(string name)
    {
        using var rig = new SessionRig("hp-match-bg");
        rig.Play(File.ReadLines(GoldenReplayTests.Log(GoldenReplayTests.Folder(), name)));
        var game = Assert.Single(rig.History.Recent());
        Assert.True(MatchPage.Load(game, rig.Session.Replays, CardDb.Empty, null).HasBattlegroundsSteps);
    }

    [Fact]
    public void Repair_uses_the_opening_events_for_a_false_mirror_and_only_records_logs_for_existing_games_once()
    {
        using var rig = new SessionRig("hp-match-repair");
        var store = rig.Session.Replays;
        var history = new HistoryStore(Path.Combine(rig.Dir, "old.db")) { Replays = store };
        var session = Directory.CreateDirectory(Path.Combine(rig.Dir, "Logs", "Hearthstone_2026_11_25_18_25_47"));
        var path = Path.Combine(session.FullName, "Power.log");
        File.WriteAllLines(path, HistoryStoreBuildTests.Game(255790).Concat(HistoryStoreBuildTests.Game(255790, "21:00:00")));
        File.SetLastWriteTime(path, new DateTime(2026, 11, 25, 21, 20, 0));
        var parsed = LogBackfill.Parse(path, new DateTime(2026, 11, 25, 18, 25, 47), CardDb.Empty);
        history.Add(parsed[0] with { Source = "live", Rank = "Gold 2" });
        var old = MatchTimelineTests.Game(null) with
        {
            HeroCardId = "HERO_01bi", OpponentHeroCardId = "HERO_01bi", PlayerClass = "WARRIOR", OpponentClass = "WARRIOR",
        };
        var text = ReplayFile.Write(new ReplayHeader(), ["E 8 O PLAY 0 HERO_09 HERO HEALTH=30", "E 10 L PLAY 0 HERO_01bi HERO HEALTH=30", "R WON"]);
        history.Add(old with { Replay = store.Save(old.Key, text) });
        LogBackfill.RepairReplays(rig.Dir, history, CardDb.Empty);
        var repaired = history.Game(old.Key)!;
        Assert.Equal("HERO_09", repaired.OpponentHeroCardId);
        Assert.Equal("PRIEST", repaired.OpponentClass);
        Assert.Equal("HERO_01bi", repaired.HeroCardId);
        var restored = history.Game(parsed[0].Key)!;
        Assert.Equal("live", restored.Source);
        Assert.NotNull(restored.Rank);
        Assert.NotNull(MatchPage.Load(restored, store, CardDb.Empty, null).Replay);
        Assert.Null(history.Game(parsed[1].Key));
        Assert.False(store.Contains(ReplayStore.FileNameFor(parsed[1].Key)));

        Assert.True(store.Delete(restored.Replay!));
        LogBackfill.RepairReplays(rig.Dir, history, CardDb.Empty);
        Assert.False(store.Contains(restored.Replay));
    }
}
