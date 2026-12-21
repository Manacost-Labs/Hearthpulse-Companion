using Hearthpulse.Core.Replay3D;

namespace Hearthpulse.Tests;

/// <summary>
/// The player's messages to the app (<c>docs/replay-3d.md</c>, "What the page tells"): each kind read with its own length
/// limit, one JSON string around the message unwrapped, anything not as the player sends it refused; and the board's
/// steps mapped to the table's by turn.
/// </summary>
public sealed class ReplayPageMessagesTests
{
    private const string Ready =
        "{\"type\":\"hp-replay-ready\",\"mode\":\"constructed\",\"steps\":10,\"turns\":["
        + "{\"turn\":0,\"firstStep\":0,\"lastStep\":1,\"kind\":\"start\"},"
        + "{\"turn\":1,\"firstStep\":2,\"lastStep\":4,\"kind\":\"turn\",\"side\":\"friendly\"},"
        + "{\"turn\":2,\"firstStep\":5,\"lastStep\":8,\"kind\":\"turn\",\"side\":\"opposing\"},"
        + "{\"turn\":2,\"firstStep\":9,\"lastStep\":9,\"kind\":\"end\"}]}";

    [Fact]
    public void Each_kind_is_read_with_its_fields()
    {
        Assert.Equal(new ReplayStepMessage(12, 3), ReplayPageMessages.Read("{\"type\":\"hp-replay-step\",\"step\":12,\"turn\":3}"));
        Assert.Equal(new ReplayProgressMessage(2, 5), ReplayPageMessages.Read("{\"type\":\"hp-replay-progress\",\"loaded\":2,\"total\":5}"));
        Assert.Equal(
            new ReplayCardMessage("BG_CS2_065", "leaderboard", "friendly"),
            ReplayPageMessages.Read("{\"type\":\"hp-replay-card\",\"cardId\":\"BG_CS2_065\",\"zone\":\"leaderboard\",\"side\":\"friendly\"}"));
        Assert.Equal(new ReplayCardMessage(null, null, null), ReplayPageMessages.Read("{\"type\":\"hp-replay-card\",\"cardId\":null}"));
        // The detail goes to the log: without control characters.
        Assert.Equal(
            new ReplayErrorMessage(ReplayPageError.PackBroken, "badsha"),
            ReplayPageMessages.Read("{\"type\":\"hp-replay-error\",\"code\":\"pack-broken\",\"detail\":\"bad\\nsha\"}"));

        var ready = Assert.IsType<ReplayReadyMessage>(ReplayPageMessages.Read(Ready));
        Assert.False(ready.Battlegrounds);
        Assert.Equal(10, ready.Steps);
        Assert.Equal([ReplayTurnKind.Start, ReplayTurnKind.Turn, ReplayTurnKind.Turn, ReplayTurnKind.End], ready.Turns.Select(t => t.Kind));
        Assert.Equal("opposing", ready.Turns[2].Side);
    }

    [Theory]
    [InlineData("pack-missing", ReplayPageError.PackMissing)]
    [InlineData("pack-broken", ReplayPageError.PackBroken)]
    [InlineData("pack-version", ReplayPageError.PackVersion)]
    [InlineData("replay-unsupported", ReplayPageError.ReplayUnsupported)]
    [InlineData("webgl", ReplayPageError.WebGl)]
    [InlineData("something-new", ReplayPageError.Other)]
    [InlineData(null, ReplayPageError.Other)]
    public void Error_codes_unknown_to_the_app_are_other(string? code, ReplayPageError expected) =>
        Assert.Equal(expected, ReplayPageMessages.ErrorCodeOf(code));

    [Fact]
    public void A_battlegrounds_ready_carries_each_combats_result()
    {
        var json = "{\"type\":\"hp-replay-ready\",\"mode\":\"battlegrounds\",\"steps\":6,\"turns\":["
                   + "{\"turn\":1,\"firstStep\":0,\"lastStep\":2,\"kind\":\"turn\",\"result\":\"WIN\"},"
                   + "{\"turn\":2,\"firstStep\":3,\"lastStep\":4,\"kind\":\"turn\",\"result\":\"TIE\"},"
                   + "{\"turn\":3,\"firstStep\":5,\"lastStep\":5,\"kind\":\"turn\",\"result\":\"LOSS\"}]}";
        var ready = Assert.IsType<ReplayReadyMessage>(ReplayPageMessages.Read(json));
        Assert.True(ready.Battlegrounds);
        Assert.Equal([ReplayFightResult.Win, ReplayFightResult.Tie, ReplayFightResult.Loss], ready.Turns.Select(t => t.Result));
    }

    [Fact]
    public void A_message_inside_one_json_string_is_unwrapped_once()
    {
        var inner = "{\"type\":\"hp-replay-progress\",\"loaded\":1,\"total\":5}";
        var once = System.Text.Json.JsonSerializer.Serialize(inner);
        Assert.Equal(new ReplayProgressMessage(1, 5), ReplayPageMessages.Read(once));
        Assert.Null(ReplayPageMessages.Read(System.Text.Json.JsonSerializer.Serialize(once)));
        Assert.Null(ReplayPageMessages.Read("\"hp-replay-step\""));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"step\":3}")]
    [InlineData("{\"type\":\"hp-replay-other\"}")]
    [InlineData("{\"type\":\"hp-replay-step\",\"step\":\"3\",\"turn\":1}")]
    [InlineData("{\"type\":\"hp-replay-step\",\"step\":1.5,\"turn\":1}")]
    [InlineData("{\"type\":\"hp-replay-step\",\"step\":-1,\"turn\":1}")]
    [InlineData("{\"type\":\"hp-replay-progress\",\"loaded\":6,\"total\":5}")]
    [InlineData("{\"type\":\"hp-replay-progress\",\"loaded\":0,\"total\":0}")]
    [InlineData("{\"type\":\"hp-replay-card\",\"cardId\":\"../x\"}")]
    [InlineData("{\"type\":\"hp-replay-card\",\"cardId\":7}")]
    [InlineData("{\"type\":\"hp-replay-ready\",\"steps\":0,\"turns\":[]}")]
    [InlineData("{\"type\":\"hp-replay-ready\",\"steps\":5,\"turns\":[{\"turn\":1,\"firstStep\":1,\"lastStep\":4,\"kind\":\"turn\"}]}")]
    [InlineData("{\"type\":\"hp-replay-ready\",\"steps\":5,\"turns\":[{\"turn\":1,\"firstStep\":0,\"lastStep\":3,\"kind\":\"turn\"}]}")]
    [InlineData("{\"type\":\"hp-replay-ready\",\"steps\":5,\"turns\":[{\"turn\":1,\"firstStep\":0,\"lastStep\":4,\"kind\":\"round\"}]}")]
    public void Anything_not_as_the_player_sends_it_is_refused(string? json) => Assert.Null(ReplayPageMessages.Read(json));

    [Fact]
    public void Each_kind_has_its_own_length_limit()
    {
        string Padded(string head, int length) => head + ",\"pad\":\"" + new string('x', Math.Max(0, length - head.Length - 10)) + "\"}";

        Assert.NotNull(ReplayPageMessages.Read(Padded("{\"type\":\"hp-replay-step\",\"step\":1,\"turn\":1", 250)));
        Assert.Null(ReplayPageMessages.Read(Padded("{\"type\":\"hp-replay-step\",\"step\":1,\"turn\":1", 300)));
        Assert.Null(ReplayPageMessages.Read(Padded("{\"type\":\"hp-replay-progress\",\"loaded\":1,\"total\":5", 300)));
        Assert.NotNull(ReplayPageMessages.Read(Padded("{\"type\":\"hp-replay-card\",\"cardId\":\"EX1_001\"", 500)));
        Assert.Null(ReplayPageMessages.Read(Padded("{\"type\":\"hp-replay-card\",\"cardId\":\"EX1_001\"", 600)));
        Assert.NotNull(ReplayPageMessages.Read(Padded("{\"type\":\"hp-replay-error\",\"code\":\"webgl\"", 4000)));
        Assert.Null(ReplayPageMessages.Read(Padded("{\"type\":\"hp-replay-error\",\"code\":\"webgl\"", 5000)));
        Assert.Null(ReplayPageMessages.Read(Padded("{\"type\":\"hp-replay-ready\",\"steps\":1,\"turns\":[]", ReplayPageMessages.MaxLength + 10)));

        // The error's detail goes to the log only: cut short.
        var error = Assert.IsType<ReplayErrorMessage>(ReplayPageMessages.Read("{\"type\":\"hp-replay-error\",\"code\":\"other\",\"detail\":\"" + new string('d', 1000) + "\"}"));
        Assert.Equal(300, error.Detail.Length);
    }

    [Fact]
    public void A_condensed_battlegrounds_replay_maps_the_end_in_both_directions()
    {
        const string json = """
            {"type":"hp-replay-ready","mode":"battlegrounds","steps":4,"turns":[
                {"turn":1,"firstStep":0,"lastStep":2,"kind":"turn","combatStep":1},
                {"turn":1,"firstStep":3,"lastStep":3,"kind":"end"}]}
            """;
        var ready = Assert.IsType<ReplayReadyMessage>(ReplayPageMessages.Read(json));
        ReplayTableTurn[] table = [new(0, 7, false, 1, 3)];
        Assert.Equal(3, ReplayBoardMap.ToBoard(8, ready, table, 9));
        Assert.Equal(8, ReplayBoardMap.ToTable(3, ready, table, 9));
        Assert.Equal(2, ReplayBoardMap.ToBoard(7, ready, table, 9));
        Assert.Equal(7, ReplayBoardMap.ToTable(2, ready, table, 9));
    }

    [Fact]
    public void The_first_combat_step_matches_both_ways_even_when_the_total_steps_match()
    {
        const string json = """
            {"type":"hp-replay-ready","mode":"battlegrounds","steps":12,"turns":[
                {"turn":3,"firstStep":0,"lastStep":7,"kind":"turn","combatStep":6},
                {"turn":4,"firstStep":8,"lastStep":11,"kind":"turn","combatStep":8}]}
            """;
        var ready = Assert.IsType<ReplayReadyMessage>(ReplayPageMessages.Read(json));
        ReplayTableTurn[] table = [new(0, 7, false, 3, 3), new(8, 11, false, 4, 9)];
        Assert.Equal(6, ReplayBoardMap.ToBoard(3, ready, table, 12));
        Assert.Equal(3, ReplayBoardMap.ToTable(6, ready, table, 12));
        Assert.Equal(5, ReplayBoardMap.ToBoard(2, ready, table, 12));
        Assert.Equal(2, ReplayBoardMap.ToTable(5, ready, table, 12));
        Assert.Equal(8, ReplayBoardMap.ToBoard(9, ready, table, 12));
        Assert.Equal(9, ReplayBoardMap.ToTable(8, ready, table, 12));
        Assert.Equal(11, ReplayBoardMap.ToTable(11, ready, table, 12));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("4")]
    [InlineData("\"2\"")]
    [InlineData("null")]
    public void A_bad_optional_combat_step_does_not_change_the_legacy_position(string value)
    {
        var ready = Assert.IsType<ReplayReadyMessage>(ReplayPageMessages.Read(
            """{"type":"hp-replay-ready","mode":"battlegrounds","steps":4,"turns":[{"turn":2,"firstStep":0,"lastStep":3,"kind":"turn","combatStep":VALUE}]}"""
                .Replace("VALUE", value, StringComparison.Ordinal)));
        Assert.Null(Assert.Single(ready.Turns).CombatStep);
        Assert.Equal(2, ReplayBoardMap.ToTable(2, ready, [new(0, 3, false, 2, 1)], 4));
    }

    [Fact]
    public void Without_the_boards_turns_a_step_maps_as_it_is()
    {
        ReplayTableTurn[] table = [new(0, 2, true), new(3, 6, false)];
        Assert.Equal(5, ReplayBoardMap.ToTable(5, null, table, 7));
        Assert.Equal(5, ReplayBoardMap.ToBoard(5, null, table, 7));

        // The same number of steps: one to one.
        var same = (ReplayReadyMessage)ReplayPageMessages.Read(Ready)!;
        Assert.Equal(4, ReplayBoardMap.ToTable(4, same, table, 10));
        Assert.Equal(4, ReplayBoardMap.ToBoard(4, same, table, 10));
    }

    [Fact]
    public void A_step_maps_to_the_same_moment_of_the_same_turn()
    {
        var ready = (ReplayReadyMessage)ReplayPageMessages.Read(Ready)!;

        // The table: a mulligan at 0..1, turn one at 2..7, turn two at 8..13; 14 steps.
        ReplayTableTurn[] table = [new(0, 1, true), new(2, 7, false), new(8, 13, false)];
        Assert.Equal(0, ReplayBoardMap.ToTable(0, ready, table, 14));
        Assert.Equal(1, ReplayBoardMap.ToTable(1, ready, table, 14));
        Assert.Equal(2, ReplayBoardMap.ToTable(2, ready, table, 14));
        Assert.Equal(7, ReplayBoardMap.ToTable(4, ready, table, 14));
        Assert.Equal(8, ReplayBoardMap.ToTable(5, ready, table, 14));
        Assert.Equal(13, ReplayBoardMap.ToTable(9, ready, table, 14));

        Assert.Equal(0, ReplayBoardMap.ToBoard(0, ready, table, 14));
        Assert.Equal(2, ReplayBoardMap.ToBoard(2, ready, table, 14));
        Assert.Equal(4, ReplayBoardMap.ToBoard(7, ready, table, 14));
        Assert.Equal(5, ReplayBoardMap.ToBoard(8, ready, table, 14));
        Assert.Equal(8, ReplayBoardMap.ToBoard(13, ready, table, 14));

        // A table with more turns than the board: past the board's last turn, its last step.
        ReplayTableTurn[] longer = [.. table, new(14, 15, false)];
        Assert.Equal(9, ReplayBoardMap.ToBoard(15, ready, longer, 16));
    }
}
