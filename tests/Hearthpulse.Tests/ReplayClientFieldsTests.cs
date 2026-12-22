using System.Globalization;
using System.Text;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Replay;
using Logix.Power;
using static Hearthpulse.Tests.ReplayRecorderTests;
using Bg = Hearthpulse.Tests.BattlegroundsReplayTests;

namespace Hearthpulse.Tests;

/// <summary>
/// What the client draws beside the cards (<c>docs/match-replay.md</c>, "What the client draws"): corpse counters,
/// triggers, the rope and the tavern's prices. Written only while the player saw them.
/// </summary>
public sealed class ReplayClientFieldsTests
{
    private const string End = "DebugPrintPower() - BLOCK_END";
    private const string Local = "velox#21276";

    private static readonly CardDb Cards = CardDb.Parse("enUS", new MemoryStream(Encoding.UTF8.GetBytes(
        """
        [
          {"id":"HERO_09","dbfId":1,"name":"Anduin","type":"HERO","cardClass":"PRIEST"},
          {"id":"HERO_08","dbfId":2,"name":"Jaina","type":"HERO","cardClass":"MAGE"},
          {"id":"HERO_11","dbfId":3,"name":"The Lich King","type":"HERO","cardClass":"DEATHKNIGHT"},
          {"id":"RLK_511","dbfId":4,"name":"Bonedigger Geist","type":"MINION","cardClass":"DEATHKNIGHT"},
          {"id":"DEEP_015","dbfId":5,"name":"Two classes","type":"MINION","cardClass":"DEATHKNIGHT","classes":["DEATHKNIGHT","HUNTER"]}
        ]
        """)));

    // ---- Corpses ---------------------------------------------------------------------------------------------------

    [Fact]
    public void A_death_knight_s_corpses_are_what_is_left_to_spend_from_the_start_on()
    {
        var events = Play(
            [
                .. Card(22, "HERO_11", "PLAY", 1, "HERO", "tag=HEALTH value=30"),
                PlayerTag(Local, "CORPSES", 2),
                PlayerTag(Local, "CORPSES_SPENT_THIS_GAME", 1),
                PlayerTag(Local, "CORPSES", 5),
            ]);

        Assert.Equal(["V L CORPSES 0", "V L CORPSES 2", "V L CORPSES 1", "V L CORPSES 4"], Corpses(events));
    }

    [Fact]
    public void An_opponent_s_corpses_are_written_only_while_the_client_shows_their_counter()
    {
        // The log gives CORPSES for both players of every class (176014_friendly_sideboard.power.log lines 1189, 1976).
        var hidden = Play([PlayerTag("3", "CORPSES", 3), .. Card(60, "RLK_511", "HAND", 2, "MINION")]);
        Assert.Empty(Corpses(hidden));

        var shown = Play(
            [
                PlayerTag("3", "CORPSES", 3),
                .. Card(60, "RLK_511", "PLAY", 2, "MINION", "tag=HEALTH value=2"),
                PlayerTag("3", "CORPSES", 4),
                Block("DEATHS", 1, "0"),
                Zone(60, "GRAVEYARD", "RLK_511"),
                PlayerTag("3", "CORPSES", 5),
                End,
                PlayerTag("3", "CORPSES", 6),
            ]);
        // The last Death Knight card left: the counter goes, and what the log says later is not written.
        Assert.Equal(["V O CORPSES 3", "V O CORPSES 4", "V O CORPSES -1"], Corpses(shown));
    }

    [Fact]
    public void Our_own_death_knight_card_in_hand_shows_our_counter_but_a_dual_class_card_does_not()
    {
        Assert.Equal(["V L CORPSES 0"], Corpses(Play(Card(60, "RLK_511", "HAND", 1, "MINION"))));
        Assert.Empty(Corpses(Play(Card(60, "DEEP_015", "PLAY", 1, "MINION"))));
        Assert.Equal(["V L CORPSES 0"], Corpses(Play(Card(60, "EX1_509", "PLAY", 1, "MINION", "tag=CORPSE_SPENDER value=1"))));
    }

    // ---- Triggers --------------------------------------------------------------------------------------------------

    [Fact]
    public void A_trigger_names_its_card_ahead_of_what_it_did()
    {
        var events = Play(
            [
                .. Card(60, "EX1_509", "PLAY", 1, "MINION", "tag=ATK value=1", "tag=HEALTH value=2"),
                .. Card(61, "EX1_402", "PLAY", 2, "WEAPON", "tag=ATK value=1"),
                Block("TRIGGER", 60, "TRIGGER_VISUAL"),
                Tag(60, "ATK", "2", player: 1),
                Block("TRIGGER", 61, "3744"),
                Tag(61, "ATK", "3"),
                End,
                End,
            ]);

        var (minion, weapon) = (IdOf(events, "EX1_509"), IdOf(events, "EX1_402"));
        Assert.Equal([$"t {minion} TRIGGER_VISUAL", $"V {minion} ATK 2", $"t {weapon} END_OF_TURN_TRIGGER", $"V {weapon} ATK 3"], events.TakeLast(4));
        ReplayChecks.AssertNothingHidden(events);
    }

    [Fact]
    public void An_enchantment_s_trigger_is_its_bearer_s_and_a_block_without_a_shown_keyword_is_not_written()
    {
        var events = Play(
            [
                .. Card(60, "EX1_509", "PLAY", 1, "MINION", "tag=ATK value=1"),
                .. Card(70, "EX1_509e", "PLAY", 1, "ENCHANTMENT", "tag=ATTACHED value=60"),
                Block("TRIGGER", 70, "DEATHRATTLE"),
                End,
                Block("TRIGGER", 60, "0"),
                End,
                Block("TRIGGER", 60, "TAG_NOT_SET"),
                End,
                Block("POWER", 60, "TRIGGER_VISUAL"),
                End,
            ]);

        Assert.Equal([$"t {IdOf(events, "EX1_509")} DEATHRATTLE"], Triggers(events));
    }

    [Fact]
    public void An_opponent_s_secret_is_named_by_its_trigger_only_once_it_is_revealed()
    {
        var events = Play(
            [
                .. Card(62, "", "SECRET", 2, ""),
                .. Card(63, "", "SECRET", 2, ""),
                // Triggered and not revealed: nothing is written, or the file would tell which of the two it is.
                Block("TRIGGER", 63, "SECRET"),
                End,
                Block("TRIGGER", 62, "SECRET"),
                Tag(20, "DAMAGE", "2", player: 1),
                .. Show(62, "EX1_287", "tag=ZONE value=GRAVEYARD", "tag=CARDTYPE value=SPELL", "tag=SECRET value=1"),
                Tag(20, "DAMAGE", "4", player: 1),
                End,
            ]);

        var secret = events.Single(e => e.Contains(" EX1_287 ", StringComparison.Ordinal));
        Assert.Contains(" O GRAVEYARD ", secret, StringComparison.Ordinal);
        Assert.Equal([$"t {secret.Split(' ')[1]} SECRET"], Triggers(events));
        Assert.True(events.IndexOf(secret) < events.IndexOf(Triggers(events)[0]));
        ReplayChecks.AssertNothingHidden(events);
    }

    [Fact]
    public void A_card_in_the_opponent_s_hand_or_a_deck_triggers_unseen()
    {
        var events = Play(
            [
                .. Card(64, "", "HAND", 2, ""),
                Block("TRIGGER", 64, "TRIGGER_VISUAL"),
                .. Show(64, "CS2_182", "tag=CARDTYPE value=MINION"),
                Zone(64, "PLAY", "CS2_182"),
                End,
                Block("TRIGGER", 50, "TRIGGER_VISUAL"),
                End,
                Block("TRIGGER", 40, "TRIGGER_VISUAL"),
                End,
            ]);

        Assert.Empty(Triggers(events));
        ReplayChecks.AssertNothingHidden(events);
    }

    // ---- Rope ------------------------------------------------------------------------------------------------------

    [Fact]
    public void The_rope_lights_twenty_seconds_before_the_limit_and_gives_each_later_step_its_time()
    {
        var events = Timed(
            (0, PlayerTag(Local, "TIMEOUT", 75)),
            (0, "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STEP value=MAIN_READY "),
            (30, Use), (30, End),
            // The first line after the pause: its own time, not the line's before it.
            (62, Use), (62, Tag(21, "DAMAGE", "1")), (62, End),
            (71, Tag(21, "DAMAGE", "2")),
            (75, "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STEP value=MAIN_END "));

        var ready = events.IndexOf("S MAIN_READY");
        var power = IdOf(events, "CS2_034_H1");
        var hero = IdOf(events, "HERO_08");
        Assert.Equal(["B", $"U {power} -", "r 55 75", "r 62 75", "B", $"V {hero} DAMAGE 1", $"U {power} -", $"V {hero} DAMAGE 2", "r 75 75"], events.Skip(ready + 1));
    }

    [Fact]
    public void A_turn_that_ends_before_the_rope_has_none()
    {
        var events = Timed(
            (0, PlayerTag(Local, "TIMEOUT", 75)),
            (0, "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STEP value=MAIN_READY "),
            (54, "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STEP value=MAIN_END "),
            // Between turns nothing burns.
            (90, Tag(21, "DAMAGE", "1")));

        Assert.Empty(Rope(events));
    }

    [Fact]
    public void An_away_player_s_rope_burns_from_the_start_and_goes_out_at_the_first_move()
    {
        var events = Timed(
            (0, PlayerTag(Local, "TIMEOUT", 10)),
            (0, "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STEP value=MAIN_READY "),
            (3, Tag(21, "DAMAGE", "1")),
            (4, PlayerTag(Local, "TIMEOUT", 75)),
            (5, Use), (5, End),
            (60, Tag(21, "DAMAGE", "2")),
            // The next turn's limit, set just before this one ends, does not cut it.
            (61, PlayerTag(Local, "TIMEOUT", 10)),
            (61, "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STEP value=MAIN_END "));

        Assert.Equal(["r 0 10", "r 4 75", "r 55 75", "r 61 75"], Rope(events));
    }

    [Fact]
    public void Without_a_limit_or_a_clock_there_is_no_rope()
    {
        (int, string)[] turn =
        [
            (0, "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STEP value=MAIN_READY "),
            (80, "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STEP value=MAIN_END "),
        ];
        Assert.Empty(Rope(Timed(turn)));
        Assert.Empty(Rope(Record([PlayerTag(Local, "TIMEOUT", 10), turn[0].Item2, turn[1].Item2])));
    }

    // ---- Battlegrounds prices --------------------------------------------------------------------------------------

    [Fact]
    public void The_tavern_buttons_prices_are_written_when_they_change_and_not_when_a_combat_clears_them()
    {
        var events = Bg.Run(
        [
            .. Bg.Setup,
            .. Button(142, "TB_BaconShop_8p_Reroll_Button", 1),
            .. Button(144, "TB_BaconShopTechUp03_Button", 7),
            Bg.Tag(144, "COST", 6),
            Bg.Start("PLAY", 142), Bg.Tag(142, "COST", 0), End,
            // Removed for the combat, then its tags are reset (Power.log of 2026-12-20, lines 2193-2201).
            Bg.Tag(144, "ZONE", "REMOVEDFROMGAME"), Bg.Tag(144, "COST", 0), Bg.Tag(144, "COST", 7),
            // The next tavern's button with the same price.
            .. Button(244, "TB_BaconShopTechUp03_Button", 6),
        ]).Events;

        Assert.Equal(["V L FREEZE_COST 0"], events.Where(e => e.Contains(" FREEZE_COST ", StringComparison.Ordinal)));
        // The setup's own buttons have no COST tag: free.
        Assert.Equal(["V L REFRESH_COST 0", "V L REFRESH_COST 1", "V L REFRESH_COST 0"], events.Where(e => e.Contains(" REFRESH_COST ", StringComparison.Ordinal)));
        Assert.Equal(["V L UPGRADE_COST 0", "V L UPGRADE_COST 6"], events.Where(e => e.Contains(" UPGRADE_COST ", StringComparison.Ordinal)));
        Assert.Contains("V L REFRESH_COST 0", events.SkipWhile(e => e != "M REFRESH -"));
    }

    [Fact]
    public void An_upgrade_to_the_last_tier_takes_the_upgrade_price_away()
    {
        var events = Bg.Run(
        [
            .. Bg.Setup,
            Bg.Start("PLAY", 44), Bg.Tag(44, "ZONE", "SETASIDE"), .. Button(144, "TB_BaconShopTechUp03_Button", 7), End,
            Bg.Start("PLAY", 144), Bg.Tag(144, "ZONE", "SETASIDE"), End,
        ]).Events;

        Assert.Equal(["M UPGRADE -", "V L UPGRADE_COST 7", "M UPGRADE -", "V L UPGRADE_COST -1"],
            events.Where(e => e.Contains("UPGRADE", StringComparison.Ordinal)).TakeLast(4));
    }

    [Fact]
    public void A_tavern_spell_and_our_hero_power_carry_the_price_on_their_coin()
    {
        var events = Bg.Run(
        [
            .. Bg.Setup,
            .. Bg.Entity(60, "BG28_512", Bg.Bob, "PLAY", "BATTLEGROUND_SPELL", "ZONE_POSITION=4", "COST=2"),
            .. Bg.Entity(61, "BG28_571", Bg.Bob, "PLAY", "BATTLEGROUND_SPELL", "ZONE_POSITION=5", "COST=2", "BACON_COSTS_HEALTH_TO_BUY=1"),
            .. Bg.Entity(62, "BGS_004", Bg.Bob, "PLAY", "MINION", "ZONE_POSITION=6", "COST=1"),
            .. Bg.Entity(63, "BG28_HERO_400p", Bg.Me, "PLAY", "HERO_POWER", "COST=1"),
            .. Bg.Entity(64, "BG20_HERO_202p", Bg.Me, "PLAY", "HERO_POWER", "COST=1", "HIDE_COST=1"),
            Bg.Start("PLAY", 42), Bg.Tag(60, "COST", 1), End,
            Bg.Start("PLAY", 42), Bg.Tag(63, "HIDE_COST", 1), End,
            Bg.Start("PLAY", 40), Bg.Tag(60, "CONTROLLER", Bg.Me), Bg.Tag(60, "ZONE", "HAND"), Bg.Tag(60, "COST", 0), End,
        ]).Events;

        string Line(string card) => events.First(e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains($" {card} ", StringComparison.Ordinal));
        Assert.EndsWith(" BATTLEGROUND_SPELL COST=2", Line("BG28_512"), StringComparison.Ordinal);
        Assert.EndsWith(" HERO_POWER COST=1", Line("BG28_HERO_400p"), StringComparison.Ordinal);
        // Free is a price; a passive power, a spell paid in health and a minion show no coin of their own.
        Assert.EndsWith(" HERO_POWER COST=0", Line("TB_BaconShop_HP_050"), StringComparison.Ordinal);
        Assert.All(["BG28_571", "BGS_004", "BG20_HERO_202p"], card => Assert.DoesNotContain("COST", Line(card), StringComparison.Ordinal));

        var (spell, power) = (Bg.IdOf(events, "BG28_512"), Bg.IdOf(events, "BG28_HERO_400p"));
        Assert.Equal([$"V {spell} COST 1", $"V {power} COST -1"], events.Where(e => e.Contains(" COST ", StringComparison.Ordinal)));
        Assert.Contains(events, e => e.Contains(" L HAND ", StringComparison.Ordinal) && e.EndsWith(" BG28_512 BATTLEGROUND_SPELL", StringComparison.Ordinal));
    }

    // ---- File, import, upload --------------------------------------------------------------------------------------

    [Fact]
    public void The_lines_and_their_flag_pass_the_import_filter_and_stay_out_of_the_upload()
    {
        var events = Timed(
        [
            .. Card(22, "HERO_11", "PLAY", 1, "HERO", "tag=HEALTH value=30").Select(line => (0, line)),
            (0, PlayerTag(Local, "TIMEOUT", 75)),
            (0, "DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STEP value=MAIN_READY "),
            (60, Block("TRIGGER", 22, "TRIGGER_VISUAL")), (60, PlayerTag(Local, "CORPSES", 1)), (60, End),
        ]);
        var own = events.Where(IsClientLine).ToList();
        Assert.Equal(4, own.Count);
        var text = Text(ReplayFile.Constructed, events);

        var clean = ReplayImport.Sanitize(text, CardDb.Empty, out var error);
        Assert.Equal(ReplayImportError.None, error);
        var (header, body) = ReplayFile.Read(clean!)!.Value;
        Assert.Equal(events, body);
        Assert.True(header.Summary?.ClientFields);

        var (sent, upload) = ReplayFile.Read(ReplayUpload.Prepare(text, CardDb.Empty)!)!.Value;
        Assert.Equal(events.Where(e => !IsClientLine(e)), upload);
        Assert.Equal(upload.Count, sent.Events);
        Assert.Null(sent.Summary?.ClientFields);
        Assert.True(sent.Summary?.PlayDetails);

        static bool IsClientLine(string e) => e[0] is 't' or 'r' || e.Contains("CORPSES", StringComparison.Ordinal);
    }

    [Fact]
    public void Tavern_prices_pass_the_import_filter_and_stay_out_of_the_upload()
    {
        var events = Bg.Run(
        [
            .. Bg.Setup,
            .. Bg.Entity(60, "BG28_512", Bg.Bob, "PLAY", "BATTLEGROUND_SPELL", "ZONE_POSITION=4", "TECH_LEVEL=1", "COST=2"),
            Bg.Start("PLAY", 44), Bg.Tag(44, "ZONE", "SETASIDE"), Bg.Tag(60, "COST", 1), End,
        ]).Events;
        Assert.Contains(events, e => e.EndsWith(" COST=2", StringComparison.Ordinal));
        Assert.Contains($"V {Bg.IdOf(events, "BG28_512")} COST 1", events);
        Assert.Contains("V L UPGRADE_COST -1", events);
        var text = ReplayFile.WriteBattlegrounds(new ReplayHeader { Summary = Summary }, new BattlegroundsReplayData(), events);

        var clean = ReplayImport.Sanitize(text, CardDb.Empty, out var error);
        Assert.Equal(ReplayImportError.None, error);
        Assert.Equal(events, ReplayFile.Read(clean!)!.Value.Body.Take(events.Count));
        Assert.True(ReplayFile.Read(clean!)!.Value.Header.Summary?.ClientFields);

        var upload = ReplayUpload.Prepare(text, CardDb.Empty)!;
        Assert.DoesNotContain("COST", upload, StringComparison.Ordinal);
        Assert.DoesNotContain("clientFields", upload, StringComparison.Ordinal);
        Assert.Contains("B PLAY 4 BG28_512 BATTLEGROUND_SPELL TECH_LEVEL=1\n", upload, StringComparison.Ordinal);
        Assert.Contains("\nM UPGRADE -\n", upload, StringComparison.Ordinal);
    }

    [Fact]
    public void An_imported_trigger_of_a_card_back_is_cleaned_away()
    {
        string[] events = ["T 1 O 0", "E 1 O HAND 1 EX1_287 SPELL", "t 1 TRIGGER_VISUAL", "E 2 O PLAY 1 CS2_182 MINION ATK=4", "t 2 TRIGGER_VISUAL"];
        var clean = ReplayImport.Sanitize(Text(ReplayFile.Constructed, events), CardDb.Empty, out _);
        Assert.Equal(["T 1 O 0", "E 1 O HAND 1 - -", "E 2 O PLAY 1 CS2_182 MINION ATK=4", "t 2 TRIGGER_VISUAL"], ReplayFile.Read(clean!)!.Value.Body);
    }

    [Theory]
    [InlineData("t 1")]
    [InlineData("t - TRIGGER_VISUAL")]
    [InlineData("t 1 velox")]
    [InlineData("r 5")]
    [InlineData("r -1 75")]
    [InlineData("r 5 x")]
    public void A_broken_client_line_refuses_the_import(string line) =>
        Assert.Null(ReplayImport.Sanitize(Text(ReplayFile.Constructed, ["T 1 L 0", line]), CardDb.Empty, out _));

    [Fact]
    public void A_file_recorded_before_them_reads_as_before_and_claims_nothing()
    {
        string[] events = ["T 1 L 0", "E 1 L PLAY 0 HERO_09 HERO HEALTH=30", "V 1 DAMAGE 2"];
        var text = Text(ReplayFile.Constructed, events).Replace(",\"clientFields\":true", string.Empty, StringComparison.Ordinal);
        var (header, body) = ReplayFile.Read(ReplayImport.Sanitize(text, CardDb.Empty, out _)!)!.Value;
        Assert.Equal(events, body);
        Assert.Null(header.Summary?.ClientFields);
        Assert.Equal(ReplayImport.Sanitize(text, CardDb.Empty, out _, dateOnly: true), ReplayUpload.Prepare(text, CardDb.Empty));
    }

    [Fact]
    public void The_app_s_own_reader_passes_over_the_new_lines()
    {
        string[] old = ["T 1 L 0", "S MAIN_READY", "E 1 L PLAY 0 HERO_11 HERO HEALTH=30", "B", "U 1 -", "V 1 DAMAGE 2"];
        string[] now = ["T 1 L 0", "S MAIN_READY", "E 1 L PLAY 0 HERO_11 HERO HEALTH=30", "V L CORPSES 1", "r 55 75", "r 60 75", "B", "U 1 -", "t 1 TRIGGER_VISUAL", "V 1 DAMAGE 2", "V L CORPSES -1"];
        var (before, after) = (MatchReplay.ParseSeen(Text(ReplayFile.Constructed, old))!, MatchReplay.ParseSeen(Text(ReplayFile.Constructed, now))!);
        Assert.Equal(before.Frames.Select(f => (f.Action.Kind, f.Turn, f.Local.Hero?.Health)), after.Frames.Select(f => (f.Action.Kind, f.Turn, f.Local.Hero?.Health)));
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------------

    private static ReplaySummary Summary => new() { Mode = "Ranked", PlayDetails = true, ClientFields = true };

    private static string Text(string kind, IReadOnlyList<string> events) =>
        ReplayFile.Write(new ReplayHeader { Kind = kind, Summary = Summary, Events = events.Count }, events);

    private const string Use =
        "DebugPrintPower() - BLOCK_START BlockType=PLAY Entity=[entityName=X id=65 zone=PLAY zonePos=0 cardId=CS2_034_H1 player=1] EffectCardId= EffectIndex=0 Target=0 SubOption=-1 ";

    /// <summary>Records <paramref name="bodies"/> the way the app does: with card data and the raw line at hand.</summary>
    private static List<string> Play(IReadOnlyList<string> bodies) => Timed([.. bodies.Select(b => (0, b))]);

    /// <summary>As <see cref="Play"/>, each line at its second after the game's setup, with a hero power (65) to use.</summary>
    private static List<string> Timed(params (int Second, string Body)[] lines)
    {
        var parser = new PowerParser(new DateOnly(2026, 10, 23));
        var recorder = new ReplayRecorder(() => parser.LastTimestamp) { Cards = Cards };
        parser.AddListener(recorder);
        foreach (var (second, body) in Setup.Concat(Card(65, "CS2_034_H1", "PLAY", 1, "HERO_POWER")).Select(b => (0, b)).Concat(lines))
        {
            var line = string.Create(CultureInfo.InvariantCulture, $"D 12:{30 + (second / 60):00}:{second % 60:00}.0000000 GameState.{body}");
            recorder.Line = line;
            parser.Feed(line);
        }

        parser.Flush();
        return [.. recorder.Events];
    }

    private static string PlayerTag(string player, string tag, int value) =>
        string.Create(CultureInfo.InvariantCulture, $"DebugPrintPower() - TAG_CHANGE Entity={player} tag={tag} value={value} ");

    private static string Block(string type, int id, string keyword) =>
        string.Create(CultureInfo.InvariantCulture, $"DebugPrintPower() - BLOCK_START BlockType={type} Entity={id} EffectCardId= EffectIndex=0 Target=0 SubOption=-1 TriggerKeyword={keyword}");

    private static string[] Button(int id, string card, int cost) => Bg.Entity(id, card, Bg.Me, "PLAY", "GAME_MODE_BUTTON", "COST=" + cost.ToString(CultureInfo.InvariantCulture));

    private static List<string> Corpses(IEnumerable<string> events) => events.Where(e => e.Contains(" CORPSES ", StringComparison.Ordinal)).ToList();

    private static List<string> Triggers(IEnumerable<string> events) => events.Where(e => e.StartsWith("t ", StringComparison.Ordinal)).ToList();

    private static List<string> Rope(IEnumerable<string> events) => events.Where(e => e.StartsWith("r ", StringComparison.Ordinal)).ToList();

    private static string IdOf(IEnumerable<string> events, string cardId) =>
        events.First(e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains($" {cardId} ", StringComparison.Ordinal)).Split(' ')[1];
}
