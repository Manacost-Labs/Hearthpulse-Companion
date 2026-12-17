using System.Text.Json.Nodes;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// The card lists of the profile events against the site's checks (HeartPulse <c>trackerIngestion/model.ts</c>
/// <c>listLimits</c>, <c>playerGames/schema/{gameSchema,v1Lists}.ts</c>, site commit 679f078e): the own mulligan and
/// the opponent's cards played face up in Constructed, an Arena run's final deck, the Battlegrounds picks. A list the
/// site would refuse is left out whole and the game still goes; nothing hidden or named goes with them.
/// </summary>
public sealed class ProfileEventsCardListsTests
{
    private static readonly DateTime Now = new(2026, 10, 23, 0, 0, 0, DateTimeKind.Utc);

    private static GameRecord Ranked() => new()
    {
        Key = "20261022191000|Secret#1234|GT_RANKED",
        StartedAt = new DateTime(2026, 10, 22, 19, 10, 0, DateTimeKind.Utc),
        EndedAt = new DateTime(2026, 10, 22, 19, 19, 0, DateTimeKind.Utc),
        Mode = "Ranked",
        GameType = "GT_RANKED",
        Format = "FT_STANDARD",
        PlayerName = "Secret#1234",
        OpponentName = "Rival#5678",
        PlayerClass = "MAGE",
        OpponentClass = "WARRIOR",
        Result = "Win",
    };

    private static GameRecord Battlegrounds() => new()
    {
        Key = "20261022150411|Secret#1234|GT_BATTLEGROUNDS",
        StartedAt = new DateTime(2026, 10, 22, 15, 4, 11, DateTimeKind.Utc),
        EndedAt = new DateTime(2026, 10, 22, 15, 25, 11, DateTimeKind.Utc),
        Mode = "Battlegrounds",
        GameType = "GT_BATTLEGROUNDS",
        PlayerName = "Secret#1234",
        HeroCardId = "BG20_HERO_242",
        Placement = 2,
        Result = "Win",
    };

    private static List<string> Ids(JsonNode? list) => list!.AsArray().Select(n => (string)n!).ToList();

    /// <summary>A deck code (version 1, Standard) with one hero and the given dbf ids, one or two copies each.</summary>
    internal static string DeckCode(int hero, IEnumerable<int> singles, IEnumerable<int> doubles)
    {
        var bytes = new List<byte>();
        void Varint(int value)
        {
            while (value >= 0x80)
            {
                bytes.Add((byte)((value & 0x7F) | 0x80));
                value >>= 7;
            }

            bytes.Add((byte)value);
        }

        Varint(0);
        Varint(1);
        Varint(2);
        Varint(1);
        Varint(hero);
        foreach (var list in new[] { singles.ToList(), doubles.ToList() })
        {
            Varint(list.Count);
            list.ForEach(Varint);
        }

        Varint(0);
        return Convert.ToBase64String(bytes.ToArray());
    }

    [Fact]
    public void A_constructed_game_carries_its_own_mulligan_and_the_opponents_cards_played_face_up()
    {
        var game = Ranked() with
        {
            // Two copies offered, one sent back with another card; two cards dealt in their place.
            Mulligan = """{"offered":["CORE_CS2_029","CORE_CS2_029","TOY_377"],"replaced":["CORE_CS2_029","TOY_377"],"received":["VAC_321","CORE_EX1_012"]}""",
            OpponentCards = """[{"id":"CORE_CS2_108","turn":2},{"id":"bad id!","turn":3},{"id":"CORE_CS2_108","turn":5},{"id":"TTN_415","turn":6}]""",
            CardsDrawn = """[{"id":"VAC_321","turn":1}]""",
            CardsPlayed = """[{"id":"VAC_321","turn":2}]""",
        };

        var e = ProfileEvents.ForGame(game)!;
        var mulligan = e.Payload["playerMulligan"]!;

        Assert.Equal(["CORE_CS2_029", "CORE_CS2_029", "TOY_377"], Ids(mulligan["initial"]));
        Assert.Equal(["CORE_CS2_029"], Ids(mulligan["kept"]));
        Assert.Equal(["CORE_CS2_029", "TOY_377"], Ids(mulligan["replaced"]));
        Assert.Equal(["CORE_CS2_029", "VAC_321", "CORE_EX1_012"], Ids(mulligan["after"]));
        // In play order with copies; an id the site would not read is left out, the rest goes.
        Assert.Equal(["CORE_CS2_108", "CORE_CS2_108", "TTN_415"], Ids(e.Payload["opponentDeck"]!["observedCards"]));
        Assert.Null(ProfileEventSchema.Validate(e, Now));

        // Only the two lists: the own draws and plays stay on this PC, and no name goes with them.
        var body = ProfileUploader.Body([e]);
        Assert.DoesNotContain("cardsDrawn", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Secret", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Rival", body, StringComparison.Ordinal);
    }

    [Fact]
    public void A_game_without_a_seen_mulligan_or_opponent_cards_goes_without_the_lists()
    {
        var e = ProfileEvents.ForGame(Ranked())!;

        Assert.False(e.Payload.ContainsKey("playerMulligan"));
        Assert.False(e.Payload.ContainsKey("opponentDeck"));
        Assert.Null(ProfileEventSchema.Validate(e, Now));

        // Unreadable columns are treated as none.
        var broken = ProfileEvents.ForGame(Ranked() with { Mulligan = "{not json", OpponentCards = "[]" })!;
        Assert.False(broken.Payload.ContainsKey("playerMulligan"));
        Assert.False(broken.Payload.ContainsKey("opponentDeck"));
    }

    [Fact]
    public void A_mulligan_the_site_would_refuse_is_left_out_whole_and_opponent_cards_stop_at_the_limit()
    {
        var eleven = string.Join(',', Enumerable.Repeat("\"CORE_CS2_029\"", 11));
        var tooMany = ProfileEvents.ForGame(Ranked() with { Mulligan = $$"""{"offered":[{{eleven}}],"replaced":[],"received":[]}""" })!;
        var badId = ProfileEvents.ForGame(Ranked() with { Mulligan = """{"offered":["CORE_CS2_029","x"],"replaced":[],"received":[]}""" })!;
        var played = string.Join(',', Enumerable.Range(1, 80).Select(i => $$"""{"id":"CARD_{{i}}","turn":{{i / 4}}}"""));
        var longList = ProfileEvents.ForGame(Ranked() with { OpponentCards = $"[{played}]" })!;

        Assert.False(tooMany.Payload.ContainsKey("playerMulligan"));
        Assert.False(badId.Payload.ContainsKey("playerMulligan"));
        var observed = Ids(longList.Payload["opponentDeck"]!["observedCards"]);
        Assert.Equal(ProfileEvents.MaxObservedCards, observed.Count);
        Assert.Equal("CARD_1", observed[0]);
        Assert.All(new[] { tooMany, badId, longList }, e => Assert.Null(ProfileEventSchema.Validate(e, Now)));
    }

    [Fact]
    public void An_arena_run_carries_its_final_deck_when_card_data_names_every_card()
    {
        var start = new DateTime(2026, 10, 22, 18, 0, 0, DateTimeKind.Utc);
        var first = DeckCode(671, singles: [1, 2], doubles: [3]);
        // Underground Arena changes the deck during the run: the last game's code is the final deck.
        var last = DeckCode(671, singles: [1, 4], doubles: [3, 5]);
        var games = new[] { first, last }.Select((code, i) => new GameRecord
        {
            Key = $"{start.AddMinutes(i * 15):yyyyMMddHHmmss}|Secret#1234|GT_ARENA",
            StartedAt = start.AddMinutes(i * 15),
            EndedAt = start.AddMinutes(i * 15 + 10),
            Mode = "Arena",
            GameType = "GT_ARENA",
            PlayerClass = "PALADIN",
            OpponentClass = "ROGUE",
            Result = "Win",
            DeckId = 9,
            DeckCode = code,
        }).ToList();
        static string? Known(int dbf) => dbf is >= 1 and <= 5 ? $"CARD_{dbf}" : null;

        var run = ProfileEvents.ForArena(games, cardIdOfDbf: Known).Single(e => e.Type == ProfileEvents.ArenaRun);

        Assert.Equal(["CARD_1", "CARD_3", "CARD_3", "CARD_4", "CARD_5", "CARD_5"], Ids(run.Payload["finalDeckCardIds"]));
        Assert.Null(ProfileEventSchema.Validate(run, Now));

        // No card data, or a card it does not know: no deck rather than a wrong one.
        Assert.False(ProfileEvents.ForArena(games).Single(e => e.Type == ProfileEvents.ArenaRun).Payload.ContainsKey("finalDeckCardIds"));
        var unknown = ProfileEvents.ForArena(games, cardIdOfDbf: dbf => dbf == 5 ? null : Known(dbf)).Single(e => e.Type == ProfileEvents.ArenaRun);
        Assert.False(unknown.Payload.ContainsKey("finalDeckCardIds"));
        // No deck code saved at all: no deck.
        var codeless = games.Select(g => g with { DeckCode = null }).ToList();
        Assert.False(ProfileEvents.ForArena(codeless, cardIdOfDbf: Known).Single(e => e.Type == ProfileEvents.ArenaRun).Payload.ContainsKey("finalDeckCardIds"));
    }

    [Fact]
    public void A_battlegrounds_game_watched_live_carries_the_picks_it_was_offered()
    {
        BgChoice[] choices =
        [
            new(2, "discover", "BG_DISCOVER_SOURCE", ["BG_MIN_1", "BG_MIN_2", "BG_MIN_3"], ["BG_MIN_2"]),
            new(6, "trinket", null, ["BG30_MagicItem_1", "BG30_MagicItem_2"], ["BG30_MagicItem_2"]),
            new(8, "choice", null, ["BG_SPELL_1", "BG_SPELL_2"], []),
            // Unreadable for the site: a turn past 60, too many cards, a bad id. Left out, the others go.
            new(61, "discover", null, ["BG_MIN_1"], []),
            new(9, "discover", null, Enumerable.Range(1, 9).Select(i => $"BG_MIN_{i}").ToList(), []),
            new(10, "reward", null, ["BG_REWARD_1", "not an id"], []),
            new(11, "quest", null, ["BG_QUEST_1"], ["BG_QUEST_1"]),
        ];

        var e = ProfileEvents.ForGame(Battlegrounds(), choices: choices)!;
        var offers = e.Payload["offers"]!.AsArray();

        Assert.Equal([(2, "discover"), (6, "trinket"), (8, "other"), (11, "quest")], offers.Select(o => ((int)o!["turn"]!, (string)o["kind"]!)));
        Assert.Equal(["BG_MIN_1", "BG_MIN_2", "BG_MIN_3"], Ids(offers[0]!["offered"]));
        Assert.Equal("BG_MIN_2", (string?)offers[0]!["picked"]);
        // The game ended before that pick.
        Assert.Null(offers[2]!["picked"]);
        // The card that caused a Discover is not part of the site's shape.
        Assert.DoesNotContain("BG_DISCOVER_SOURCE", e.Payload.ToJsonString(), StringComparison.Ordinal);
        Assert.Null(ProfileEventSchema.Validate(e, Now));

        // A game read from the history has no picks: no offers, the game still goes.
        Assert.False(ProfileEvents.ForGame(Battlegrounds())!.Payload.ContainsKey("offers"));
    }

    [Fact]
    public void Battlegrounds_offers_stop_at_the_sites_limits()
    {
        var many = Enumerable.Range(0, 100).Select(i => new BgChoice(i % 60, "discover", null, ["BG_MIN_1", "BG_MIN_2", "BG_MIN_3"], ["BG_MIN_1"])).ToList();
        var e = ProfileEvents.ForGame(Battlegrounds(), choices: many)!;

        Assert.Equal(ProfileEvents.MaxOffers, e.Payload["offers"]!.AsArray().Count);
        Assert.Null(ProfileEventSchema.Validate(e, Now));

        // Offers that would push a game past 32 KiB are dropped; the game goes without them.
        var longIds = Enumerable.Range(0, 80)
            .Select(i => new BgChoice(i % 60, "discover", null, Enumerable.Range(0, 8).Select(j => $"BG_{i}_{j}_" + new string('X', 50)).ToList(), []))
            .ToList();
        var big = ProfileEvents.ForGame(Battlegrounds(), choices: longIds)!;
        Assert.False(big.Payload.ContainsKey("offers"));
        Assert.Null(ProfileEventSchema.Validate(big, Now));
    }

    [Theory]
    [InlineData("constructed_match", """{"playerMulligan":{"kept":["A1","A2","A3","A4","A5","A6","A7","A8","A9","A10","A11"]}}""", "playerMulligan.kept")]
    [InlineData("constructed_match", """{"playerMulligan":{"initial":["bad id"]}}""", "playerMulligan.initial.0")]
    [InlineData("constructed_match", """{"playerMulligan":["A1"]}""", "playerMulligan")]
    [InlineData("constructed_match", """{"opponentDeck":{"observedCards":"A1"}}""", "opponentDeck.observedCards")]
    [InlineData("arena_match", """{"playerMulligan":{"after":"A1"}}""", "playerMulligan.after")]
    [InlineData("battlegrounds_match", """{"offers":[{"turn":61,"kind":"discover","offered":["A1"]}]}""", "offers.0.turn")]
    [InlineData("battlegrounds_match", """{"offers":[{"turn":1,"kind":"choice","offered":["A1"]}]}""", "offers.0.kind")]
    [InlineData("battlegrounds_match", """{"offers":[{"turn":1,"kind":"other","offered":["A1","A2","A3","A4","A5","A6","A7","A8","A9"]}]}""", "offers.0.offered")]
    [InlineData("battlegrounds_match", """{"offers":[{"turn":1,"kind":"hero","offered":["A1"],"picked":"x"}]}""", "offers.0.picked")]
    [InlineData("arena_run", """{"finalDeckCardIds":["bad id"]}""", "finalDeckCardIds.0")]
    public void The_core_schema_refuses_card_lists_the_site_would_refuse(string type, string lists, string field)
    {
        var e = type switch
        {
            "constructed_match" => ProfileEvents.ForGame(Ranked())!,
            "battlegrounds_match" => ProfileEvents.ForGame(Battlegrounds())!,
            _ => ProfileEvents.ForArena([new GameRecord
            {
                Key = "20261022180000|Secret#1234|GT_ARENA",
                StartedAt = new DateTime(2026, 10, 22, 18, 0, 0, DateTimeKind.Utc),
                EndedAt = new DateTime(2026, 10, 22, 18, 10, 0, DateTimeKind.Utc),
                Mode = "Arena",
                GameType = "GT_ARENA",
                PlayerClass = "PALADIN",
                OpponentClass = "ROGUE",
                Result = "Win",
            }]).Single(x => x.Type == type),
        };
        var payload = (JsonObject)e.Payload.DeepClone();
        foreach (var (name, value) in JsonNode.Parse(lists)!.AsObject())
        {
            payload[name] = value?.DeepClone();
        }

        Assert.Null(ProfileEventSchema.Validate(e.Type, e.Payload));
        Assert.Equal(field, ProfileEventSchema.Validate(type, payload));
    }

    [Fact]
    public void The_core_schema_takes_full_lists_at_the_sites_limits()
    {
        var deck = new JsonArray([.. Enumerable.Range(1, ProfileEvents.MaxFinalDeckCards).Select(i => (JsonNode)$"CARD_{i}")]);
        var arena = new JsonObject
        {
            ["runId"] = "arena-20261022T180000Z",
            ["playerClass"] = "PALADIN",
            ["wins"] = 7,
            ["losses"] = 3,
            ["finalDeckCardIds"] = deck,
        };
        Assert.Null(ProfileEventSchema.Validate(ProfileEvents.ArenaRun, arena));
        deck.Add("CARD_41");
        Assert.Equal("finalDeckCardIds", ProfileEventSchema.Validate(ProfileEvents.ArenaRun, arena));
    }
}
