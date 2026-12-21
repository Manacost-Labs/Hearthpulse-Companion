using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Replay;
using static Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

public sealed partial class DuosReplayTests
{
    private static readonly ReplayHeader TeamHeader = new() { Summary = new ReplaySummary { Mode = "Duos" } };

    [Fact]
    public void Controller_handoff_after_the_turn_changes_is_not_a_tavern_transfer()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner),
            .. Entity(91, "BGS_100", Me, "HAND", "MINION"),
            Game("TURN", 2), Tag(91, "CONTROLLER", Partner),
            .. Entity(92, "BG25_011", Partner, "HAND", "MINION"), Tag(92, "CONTROLLER", Me),
            Game("TURN", 3), Tag(92, "ZONE_POSITION", 2),
        ]);
        Assert.DoesNotContain(recorder.Battlegrounds.Events, e => e.StartsWith("M PASS ", StringComparison.Ordinal)
            || e.StartsWith("M RECEIVE ", StringComparison.Ordinal) || e.Contains(" BG25_011 ", StringComparison.Ordinal));
    }

    [Fact]
    public void The_local_hand_can_send_and_receive_without_revealing_the_partners_other_cards()
    {
        var recorder = Run([.. DuosSetup(),
            .. Entity(91, "BG25_011", Me, "HAND", "MINION", "ZONE_POSITION=1"),
            .. Entity(92, "BGS_100", Partner, "HAND", "MINION", "ZONE_POSITION=1"),
            .. Entity(93, "BG28_810", Partner, "HAND", "BATTLEGROUND_SPELL", "ZONE_POSITION=2"),
            Tag(91, "CONTROLLER", Partner), Tag(91, "ATK", 99),
            Tag(93, "CONTROLLER", Me), Tag(93, "ZONE_POSITION", 1),
        ]);
        var text = recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData());
        var shared = ReplayUpload.Prepare(text, CardDb.Empty);
        Assert.NotNull(shared);
        Assert.StartsWith("HPR5\n", shared, StringComparison.Ordinal);
        Assert.DoesNotContain("BGS_100", shared, StringComparison.Ordinal);
        Assert.DoesNotContain("ATK 99", shared, StringComparison.Ordinal);
        Assert.DoesNotContain(" P HAND ", shared, StringComparison.Ordinal);
        var frames = BattlegroundsMatchReplay.Parse(shared)!.Frames;
        var pass = Assert.Single(frames, f => f.Kind == MatchStepKind.Pass);
        var receive = Assert.Single(frames, f => f.Kind == MatchStepKind.Receive);
        Assert.Equal("BG25_011", pass.Actor?.CardId);
        Assert.DoesNotContain(pass.Cards, c => c.CardId == "BG25_011");
        Assert.Equal("BG28_810", receive.Actor?.CardId);
        Assert.Contains(receive.Cards, c => c.CardId == "BG28_810" && c.Zone == "HAND" && c.Side == 'L');
        Assert.Equal(shared, ReplayImport.Sanitize(shared, CardDb.Empty, out _));
    }

    [Fact]
    public void The_marker_keeps_the_received_card_even_when_it_moves_again_before_the_next_step()
    {
        var recorder = Run([.. DuosSetup(),
            .. Entity(91, "BG25_011", Partner, "HAND", "MINION", "ZONE_POSITION=1"),
            Tag(91, "CONTROLLER", Me), Tag(91, "ZONE", "PLAY"),
        ]);
        var text = recorder.Battlegrounds.Text(TeamHeader, new BattlegroundsReplayData());
        var shared = ReplayUpload.Prepare(text, CardDb.Empty);
        Assert.NotNull(shared);
        var receive = Assert.Single(BattlegroundsMatchReplay.Parse(shared)!.Frames, f => f.Kind == MatchStepKind.Receive);
        Assert.Equal("BG25_011", receive.Actor?.CardId);
        Assert.Equal("HAND", receive.Actor?.Zone);
        Assert.Contains(receive.Cards, c => c is { CardId: "BG25_011", Zone: "PLAY" });
    }

    [Fact]
    public void A_controller_change_in_combat_or_bobs_shop_is_not_a_pass()
    {
        var recorder = Run([.. DuosSetup(),
            .. Entity(91, "BGS_100", Bob, "HAND", "MINION"), Tag(91, "CONTROLLER", Me),
            .. CombatSetup(), .. Entity(92, "BG25_011", Partner, "HAND", "MINION"), Tag(92, "CONTROLLER", Me),
        ]);
        Assert.DoesNotContain(recorder.Events, e => e.StartsWith("M PASS ", StringComparison.Ordinal) || e.StartsWith("M RECEIVE ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Partner, 1)]
    [InlineData(Bob, 0)]
    [InlineData(Me, 0)]
    [InlineData(0, 0)]
    public void Explicit_teammate_tag_works_without_a_third_player_only_for_another_team_member(int teammate, int count)
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", teammate),
            .. Entity(91, "BG25_011", Me, "HAND", "MINION", "ZONE_POSITION=1"),
            .. Entity(93, "BG28_810", Partner, "HAND", "BATTLEGROUND_SPELL", "ZONE_POSITION=2"),
            Tag(91, "CONTROLLER", Partner), Tag(93, "CONTROLLER", Me),
        ]);
        Assert.Equal(count, recorder.Events.Count(e => e.StartsWith("M PASS ", StringComparison.Ordinal)));
        Assert.Equal(count, recorder.Events.Count(e => e.StartsWith("M RECEIVE ", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_current_duos_fighter_identifies_the_team_board_before_the_hero_with_no_team_tag_appears()
    {
        var recorder = Run([.. HdtSetup(), Player("BACON_DUO_TEAMMATE_PLAYER_ID", Partner), Game("TURN", 2),
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Partner),
            .. Entity(120, "BG25_011", Me, "PLAY", "MINION", "ATK=4", "HEALTH=4", "ZONE_POSITION=1"),
            .. Entity(121, "TB_BaconShop_HERO_08", Bob, "PLAY", "HERO", "PLAYER_ID=5", "HEALTH=30"),
            Player("HERO_ENTITY", 121), Start("ATTACK", 120), End,
            Player("BACON_CURRENT_COMBAT_PLAYER_ID", Me),
            .. Entity(122, "BGS_100", Me, "PLAY", "MINION", "ZONE_POSITION=1"),
            Player("HERO_ENTITY", 10), Game("TURN", 3), Player("BACON_CURRENT_COMBAT_PLAYER_ID", 0),
        ]);
        var lines = recorder.Events;
        Assert.Single(lines, e => e.StartsWith("F 1 ", StringComparison.Ordinal));
        Assert.Contains(lines, e => e.Contains(" P PLAY 1 BG25_011 MINION", StringComparison.Ordinal));
        Assert.Contains(lines, e => e.Contains(" L PLAY 1 BGS_100 MINION", StringComparison.Ordinal));
        Assert.Single(lines, e => e.StartsWith("f ", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("E 9 L HAND 1 BGS_004 MINION\nY 9", "M PASS 9", "X 9")]
    [InlineData("E 9 B PLAY 1 BGS_004 MINION", "M PASS 9", "X 9")]
    [InlineData("E 9 L PLAY 1 BGS_004 MINION", "M PASS 9", "X 9")]
    [InlineData("E 9 L HAND 1 BGS_004 MINION", "M PASS 9", "X 8")]
    [InlineData("E 9 L HAND 1 BGS_004 MINION", "M PASS 9", "M REFRESH -")]
    [InlineData("E 9 L HAND 1 BGS_004 MINION", "M RECEIVE 9", "E 9 L HAND 1 BGS_039 MINION")]
    [InlineData("V L RESOURCES_USED 3", "M RECEIVE 9", "E 9 B PLAY 1 BGS_039 MINION")]
    [InlineData("V L RESOURCES_USED 3", "M RECEIVE 9", "E 10 L HAND 1 BGS_039 MINION")]
    public void Transfers_with_an_id_must_match_the_change_of_our_hand(string before, string move, string after)
    {
        var header = new ReplayHeader { Summary = new ReplaySummary { Mode = "Duos" } };
        var body = ReplayFile.WriteBattlegrounds(header, new BattlegroundsReplayData(), ["T 1 0", .. before.Split('\n'), move, after]);
        Assert.Null(ReplayImport.Sanitize(body, CardDb.Empty, out _));
        var direct = BattlegroundsMatchReplay.Parse(body);
        var transfer = Assert.Single(direct!.Frames, frame => frame.Kind is MatchStepKind.Pass or MatchStepKind.Receive);
        Assert.Null(transfer.Actor);
    }

    [Theory]
    [InlineData("HPR4", "Duos", "T 1 0")]
    [InlineData("HPR5", "Duos", "F 1 0")]
    [InlineData("HPR5", "Battlegrounds", "T 1 0")]
    public void Only_a_duos_tavern_in_version_5_accepts_passes(string magic, string mode, string phase)
    {
        var header = new ReplayHeader { Summary = new ReplaySummary { Mode = mode } };
        var body = ReplayFile.WriteBattlegrounds(header, new BattlegroundsReplayData(), [phase, "M PASS -"]);
        Assert.Null(ReplayImport.Sanitize(magic + body[4..], CardDb.Empty, out _));
    }
}
