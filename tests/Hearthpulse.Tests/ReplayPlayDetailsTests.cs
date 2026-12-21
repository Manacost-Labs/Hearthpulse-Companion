using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Replay;
using static Hearthpulse.Tests.ReplayRecorderTests;

namespace Hearthpulse.Tests;

/// <summary>
/// What the 3D player (Prometeusz) needed from a Constructed replay: the target of a play or a use, both players'
/// fatigue, a secret's lock and sheath and a location's cooldown (<c>docs/match-replay.md</c>, "Data for the 3D
/// player"). The line shapes are the ones real logs have; each test names its source.
/// </summary>
public sealed class ReplayPlayDetailsTests
{
    private const string End = "DebugPrintPower() - BLOCK_END";

    [Fact]
    public void A_play_from_hand_takes_the_target_set_inside_its_block()
    {
        // arena.power.log (.hp-cache/arena-logs) line 1131: CARD_TARGET comes after RESOURCES_USED, before ZONE=PLAY.
        var events = Record(
            [
                .. Card(84, "NEW1_017", "HAND", 1, "MINION", "tag=ATK value=1", "tag=HEALTH value=2"),
                .. Card(4, "EX1_509", "PLAY", 2, "MINION", "tag=ATK value=1", "tag=HEALTH value=2"),
                Start("PLAY", 84, "HAND", "NEW1_017", 1),
                "DebugPrintPower() -     TAG_CHANGE Entity=velox#21276 tag=RESOURCES_USED value=1 ",
                Tag(84, "CARD_TARGET", "4", player: 1),
                Zone(84, "PLAY", "NEW1_017", player: 1),
                End,
            ]);

        Assert.Contains($"P {IdOf(events, "NEW1_017")} {IdOf(events, "EX1_509")}", events);
    }

    [Fact]
    public void A_card_from_hand_does_not_take_a_target_it_kept_from_an_earlier_play()
    {
        var events = Record(
            [
                .. Card(85, "CS2_029", "HAND", 1, "SPELL", "tag=CARD_TARGET value=4"),
                .. Card(4, "EX1_509", "PLAY", 2, "MINION", "tag=ATK value=1", "tag=HEALTH value=2"),
                Start("PLAY", 85, "HAND", "CS2_029", 1),
                Zone(85, "PLAY", "CS2_029", player: 1),
                End,
            ]);

        Assert.Contains($"P {IdOf(events, "CS2_029")} -", events);
    }

    [Fact]
    public void A_hero_power_use_is_written_with_its_target_once_the_block_set_it()
    {
        // 20457_new_format.power.log (.hp-cache/ext-logs): Fireblast at Garrosh, at a Frothing Berserker, then twice at
        // Garrosh, the last time without a CARD_TARGET line (the tag already holds him).
        var events = Record(
            [
                .. Card(65, "CS2_034_H1", "PLAY", 1, "HERO_POWER"),
                .. Card(61, "EX1_604", "PLAY", 2, "MINION", "tag=ATK value=2", "tag=HEALTH value=4"),
                .. Use(65, target: 21, damaged: 21, used: 2),
                .. Use(65, target: 61, damaged: 61, used: 4),
                .. Use(65, target: 21, damaged: 21, used: 6),
                .. Use(65, target: null, damaged: 21, used: 8),
            ]);

        var power = IdOf(events, "CS2_034_H1");
        var hero = IdOf(events, "HERO_08");
        var berserker = IdOf(events, "EX1_604");
        Assert.Equal(
            [$"U {power} {hero}", $"U {power} {berserker}", $"U {power} {hero}", $"U {power} {hero}"],
            events.Where(e => e.StartsWith("U ", StringComparison.Ordinal)));
        // The use follows the mana it cost and comes before its effect.
        var last = events.Skip(events.ToList().LastIndexOf("B")).ToList();
        Assert.Equal(["B", "V L RESOURCES_USED 8", $"U {power} {hero}", $"V {hero} DAMAGE 4"], last);
    }

    [Fact]
    public void A_use_without_a_target_has_none()
    {
        // 54613_shuffle_deck.power.log (.hp-cache/ext-logs) line 802: Reinforce, a POWER block with a Silver Hand Recruit.
        var events = Record(
            [
                .. Card(66, "HERO_04bp", "PLAY", 1, "HERO_POWER"),
                Start("PLAY", 66, "PLAY", "HERO_04bp", 1),
                "DebugPrintPower() -     TAG_CHANGE Entity=velox#21276 tag=RESOURCES_USED value=2 ",
                Start("POWER", 66, "PLAY", "HERO_04bp", 1),
                .. Card(79, "CS2_101t", "PLAY", 1, "MINION", "tag=ATK value=1", "tag=HEALTH value=1"),
                End,
                End,
            ]);

        var power = IdOf(events, "HERO_04bp");
        var use = events.ToList().IndexOf($"U {power} -");
        Assert.True(use > 0);
        Assert.True(use < events.ToList().FindIndex(e => e.Contains("CS2_101t", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_use_that_offers_a_choice_is_written_before_the_choice()
    {
        var events = Record(
            [
                .. Card(67, "HERO_07ebp", "PLAY", 1, "HERO_POWER"),
                .. Card(70, "TLC_515", "SETASIDE", 1, "SPELL"),
                .. Card(71, "CS2_029", "SETASIDE", 1, "SPELL"),
                Start("PLAY", 67, "PLAY", "HERO_07ebp", 1),
                "DebugPrintEntityChoices() - id=3 Player=velox#21276 TaskList=12 ChoiceType=GENERAL CountMin=1 CountMax=1",
                "DebugPrintEntityChoices() -   Source=[entityName=X id=67 zone=PLAY zonePos=0 cardId=HERO_07ebp player=1]",
                "DebugPrintEntityChoices() -   Entities[0]=[entityName=A id=70 zone=SETASIDE zonePos=0 cardId=TLC_515 player=1]",
                "DebugPrintEntityChoices() -   Entities[1]=[entityName=B id=71 zone=SETASIDE zonePos=0 cardId=CS2_029 player=1]",
                End,
            ]);

        var power = IdOf(events, "HERO_07ebp");
        Assert.Equal(events.ToList().IndexOf($"U {power} -") + 1, events.ToList().IndexOf("C GENERAL HERO_07ebp TLC_515,CS2_029"));
    }

    [Fact]
    public void Fatigue_is_written_for_both_players()
    {
        // toki.power.log (.hp-cache/ext-logs) line 8642: inside BLOCK_START BlockType=FATIGUE,
        // TAG_CHANGE Entity=TestPlayer#1 tag=FATIGUE value=1, then the hero's DAMAGE.
        var events = Record(
            [
                Start("FATIGUE", 20, "PLAY", "HERO_09", 1),
                "DebugPrintPower() -     TAG_CHANGE Entity=velox#21276 tag=FATIGUE value=1 ",
                Tag(20, "DAMAGE", "1", player: 1),
                End,
                "DebugPrintPower() - TAG_CHANGE Entity=3 tag=FATIGUE value=1 ",
                "DebugPrintPower() - TAG_CHANGE Entity=3 tag=FATIGUE value=2 ",
            ]);

        Assert.Equal(["V L FATIGUE 1", "V O FATIGUE 1", "V O FATIGUE 2"], events.Where(e => e.Contains("FATIGUE", StringComparison.Ordinal)));
    }

    [Fact]
    public void Our_secret_carries_its_lock_and_their_card_back_does_not()
    {
        // Real logs give SECRET_LOCKED by name (Hearthstone_2026_12_15_12_24_01/Power.log line 5332, value 0).
        var events = Record(
            [
                .. Card(69, "EX1_130", "SECRET", 1, "SPELL", "tag=SECRET value=1", "tag=SECRET_LOCKED value=1"),
                Tag(69, "SECRET_LOCKED", "0", player: 1),
                .. Card(64, "", "DECK", 2, ""),
                Zone(64, "HAND"),
                .. Show(64, "EX1_130", "tag=CARDTYPE value=SPELL", "tag=SECRET value=1", "tag=SECRET_LOCKED value=1"),
                Zone(64, "SECRET", "EX1_130"),
                Tag(64, "SECRET_LOCKED", "0"),
            ]);

        ReplayChecks.AssertNothingHidden(events);
        var ours = IdOf(events, "EX1_130");
        Assert.Contains(events, e => e.StartsWith($"E {ours} L SECRET ", StringComparison.Ordinal) && e.EndsWith(" SECRET_LOCKED=1", StringComparison.Ordinal));
        Assert.Equal([$"V {ours} SECRET_LOCKED 0"], events.Where(e => e.StartsWith("V ", StringComparison.Ordinal) && e.Contains("SECRET_LOCKED", StringComparison.Ordinal)));
        Assert.DoesNotContain(events, e => e.Contains(" O SECRET ", StringComparison.Ordinal) && e.Contains("SECRET_LOCKED", StringComparison.Ordinal));
    }

    [Fact]
    public void Our_secret_is_exhausted_through_its_owner_s_turn_and_a_card_back_a_quest_or_a_minion_is_not()
    {
        // 176014_friendly_sideboard.power.log (.hp-cache/ext-logs) lines 7775-7999: Judgment of Justice, played on its
        // owner's turn, gets EXHAUSTED 1 after ZONE=SECRET and 0 at that turn's MAIN_END. arena.power.log line 6921: the
        // opponent's quest Bazaar Burglary gets it too.
        var events = Record(
            [
                .. Card(117, "WC_033", "HAND", 1, "SPELL", "tag=SECRET value=1"),
                Start("PLAY", 117, "HAND", "WC_033", 1),
                Zone(117, "SECRET", "WC_033", player: 1),
                Tag(117, "EXHAUSTED", "1", player: 1),
                End,
                .. Card(118, "EX1_130", "SECRET", 1, "SPELL", "tag=SECRET value=1", "tag=EXHAUSTED value=1"),
                .. Card(65, "", "SECRET", 2, "", "tag=SECRET value=1"),
                Tag(65, "EXHAUSTED", "1"),
                .. Card(62, "ULD_326", "SECRET", 2, "SPELL", "tag=QUEST value=1", "tag=QUEST_PROGRESS_TOTAL value=4"),
                Tag(62, "EXHAUSTED", "1"),
                .. Card(4, "EX1_509", "PLAY", 1, "MINION", "tag=ATK value=1", "tag=HEALTH value=2", "tag=EXHAUSTED value=1"),
                Tag(117, "EXHAUSTED", "0", player: 1),
                Zone(118, "GRAVEYARD", "EX1_130", player: 1),
            ]);

        ReplayChecks.AssertNothingHidden(events);
        var played = IdOf(events, "WC_033");
        var created = IdOf(events, "EX1_130");
        Assert.Equal(
            [$"V {played} EXHAUSTED 1", $"E {created} L SECRET 0 EX1_130 SPELL EXHAUSTED=1", $"V {played} EXHAUSTED 0"],
            events.Where(e => e.Contains("EXHAUSTED", StringComparison.Ordinal)));
        Assert.Contains($"E {created} L GRAVEYARD 0 EX1_130 SPELL", events);
    }

    [Fact]
    public void A_location_in_play_carries_its_cooldown_and_its_use_its_target()
    {
        // reference/repos/firestone/test-tools/top.log line 2293: Spawning Pool (SC_000), LOCATION_ACTION_COOLDOWN 1.
        var events = Record(
            [
                .. Card(70, "SC_000", "PLAY", 1, "LOCATION", "tag=HEALTH value=3", "tag=LOCATION_ACTION_COOLDOWN value=1"),
                Tag(70, "LOCATION_ACTION_COOLDOWN", "0", player: 1),
                .. Card(4, "EX1_509", "PLAY", 2, "MINION", "tag=ATK value=1", "tag=HEALTH value=2"),
                Start("PLAY", 70, "PLAY", "SC_000", 1),
                Tag(70, "CARD_TARGET", "4", player: 1),
                Tag(70, "LOCATION_ACTION_COOLDOWN", "1", player: 1),
                End,
                .. Card(71, "SC_000", "HAND", 1, "LOCATION", "tag=LOCATION_ACTION_COOLDOWN value=1"),
                .. Card(72, "CORE_CS2_120", "PLAY", 1, "MINION", "tag=ATK value=2", "tag=LOCATION_ACTION_COOLDOWN value=1"),
            ]);

        var location = IdOf(events, "SC_000");
        Assert.Contains(events, e => e.StartsWith($"E {location} L PLAY ", StringComparison.Ordinal) && e.Contains(" LOCATION_ACTION_COOLDOWN=1", StringComparison.Ordinal));
        Assert.Equal(
            [$"V {location} LOCATION_ACTION_COOLDOWN 0", $"U {location} {IdOf(events, "EX1_509")}", $"V {location} LOCATION_ACTION_COOLDOWN 1"],
            events.Where(e => e.StartsWith($"V {location} ", StringComparison.Ordinal) || e.StartsWith("U ", StringComparison.Ordinal)));
        Assert.Single(events, e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains("LOCATION_ACTION_COOLDOWN", StringComparison.Ordinal));
    }

    [Fact]
    public void The_new_lines_pass_the_import_filter_and_leave_the_upload_until_the_site_takes_them()
    {
        var events = Record(
            [
                .. Card(69, "EX1_130", "SECRET", 1, "SPELL", "tag=SECRET value=1", "tag=SECRET_LOCKED value=1", "tag=EXHAUSTED value=1"),
                Tag(69, "SECRET_LOCKED", "0", player: 1),
                Tag(69, "EXHAUSTED", "0", player: 1),
                .. Card(70, "SC_000", "PLAY", 1, "LOCATION", "tag=HEALTH value=3", "tag=LOCATION_ACTION_COOLDOWN value=1"),
                Tag(70, "LOCATION_ACTION_COOLDOWN", "0", player: 1),
                "DebugPrintPower() - TAG_CHANGE Entity=velox#21276 tag=FATIGUE value=1 ",
                .. Card(84, "NEW1_017", "HAND", 1, "MINION", "tag=ATK value=1", "tag=HEALTH value=2"),
                Start("PLAY", 84, "HAND", "NEW1_017", 1),
                Tag(84, "CARD_TARGET", "70", player: 1),
                Zone(84, "PLAY", "NEW1_017", player: 1),
                End,
            ]);
        var header = new ReplayHeader { Summary = new ReplaySummary { Mode = "Ranked", PlayDetails = true }, Events = events.Count };
        var text = ReplayFile.Write(header, events);

        var clean = ReplayImport.Sanitize(text, CardDb.Empty, out var error);

        Assert.Equal(ReplayImportError.None, error);
        Assert.Contains("\"playDetails\":true", clean, StringComparison.Ordinal);
        var cleanLines = clean!.Split('\n');
        Assert.All(events, line => Assert.Contains(line, cleanLines));

        var upload = ReplayUpload.Prepare(text, CardDb.Empty);
        Assert.NotNull(upload);
        var (sent, body) = ReplayFile.Read(upload)!.Value;
        Assert.DoesNotContain(body, e => e.Contains("FATIGUE", StringComparison.Ordinal) || e.Contains("SECRET_LOCKED", StringComparison.Ordinal)
            || e.Contains("EXHAUSTED", StringComparison.Ordinal) || e.Contains("LOCATION_ACTION_COOLDOWN", StringComparison.Ordinal));
        Assert.Contains(body, e => e.StartsWith("E ", StringComparison.Ordinal) && e.EndsWith(" EX1_130 SPELL", StringComparison.Ordinal));
        Assert.Contains($"P {IdOf(events, "NEW1_017")} {IdOf(events, "SC_000")}", body);
        Assert.Equal(body.Count, sent.Events);
        Assert.Equal(events.Count - 4, sent.Events);
        Assert.Null(sent.Summary?.PlayDetails);
        Assert.Equal("Ranked", sent.Summary?.Mode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_upload_does_not_claim_play_details_the_site_cannot_take(bool secret)
    {
        // A game without a lock, sheath, cooldown or fatigue loses nothing but the flag: the site's reader cannot tell it
        // from one that lost them. The local file and its Share copy keep it.
        var events = Record(
            [
                .. secret ? Card(69, "EX1_130", "SECRET", 1, "SPELL", "tag=SECRET value=1", "tag=EXHAUSTED value=1") : Array.Empty<string>(),
                .. Card(84, "NEW1_017", "HAND", 1, "MINION", "tag=ATK value=1", "tag=HEALTH value=2"),
                .. Card(4, "EX1_509", "PLAY", 2, "MINION", "tag=ATK value=1", "tag=HEALTH value=2"),
                Start("PLAY", 84, "HAND", "NEW1_017", 1),
                Tag(84, "CARD_TARGET", "4", player: 1),
                Zone(84, "PLAY", "NEW1_017", player: 1),
                End,
            ]);
        var text = ReplayFile.Write(new ReplayHeader { Summary = new ReplaySummary { Mode = "Ranked", MinionSleep = true, PlayDetails = true }, Events = events.Count }, events);

        var (sent, body) = ReplayFile.Read(ReplayUpload.Prepare(text, CardDb.Empty)!)!.Value;

        Assert.Null(sent.Summary?.PlayDetails);
        Assert.True(sent.Summary?.MinionSleep);
        Assert.Contains($"P {IdOf(events, "NEW1_017")} {IdOf(events, "EX1_509")}", body);
        Assert.Equal(events.Count, body.Count);
        Assert.DoesNotContain(body, e => e.Contains("EXHAUSTED", StringComparison.Ordinal));
        Assert.Contains("\"playDetails\":true", ReplayImport.Sanitize(text, CardDb.Empty, out _, dateOnly: true), StringComparison.Ordinal);
    }

    [Fact]
    public void A_deity_sigil_s_exhausted_state_stays_in_a_battlegrounds_upload()
    {
        // The site's filter takes a sigil's EXHAUSTED: only a Constructed secret's is left out of the upload.
        var recorder = BattlegroundsReplayTests.Run(BattlegroundsReplayTests.SigilGame());
        var sigil = Assert.Single(recorder.Events, e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains(" L SECRET ", StringComparison.Ordinal)).Split(' ')[1];

        var upload = ReplayUpload.Prepare(recorder.Battlegrounds.Text(new ReplayHeader(), new BattlegroundsReplayData()), CardDb.Empty);

        Assert.NotNull(upload);
        var lines = upload.Split('\n');
        Assert.Contains($"V {sigil} EXHAUSTED 1", lines);
        Assert.Contains($"V {sigil} EXHAUSTED 0", lines);
    }

    /// <summary>A use of a hero power (a PLAY block, then its POWER block that deals 1 damage); no target line when null.</summary>
    private static string[] Use(int power, int? target, int damaged, int used) =>
    [
        Start("PLAY", power, "PLAY", "CS2_034_H1", 1),
        $"DebugPrintPower() -     TAG_CHANGE Entity=velox#21276 tag=RESOURCES_USED value={used} ",
        .. target is { } id ? [Tag(power, "CARD_TARGET", id.ToString(System.Globalization.CultureInfo.InvariantCulture), player: 1)] : Array.Empty<string>(),
        Start("POWER", power, "PLAY", "CS2_034_H1", 1),
        Tag(damaged, "DAMAGE", (used / 2).ToString(System.Globalization.CultureInfo.InvariantCulture)),
        End,
        End,
    ];

    private static string Start(string type, int id, string zone, string cardId, int player) =>
        $"DebugPrintPower() - BLOCK_START BlockType={type} Entity=[entityName=X id={id} zone={zone} zonePos=0 cardId={cardId} player={player}] EffectCardId=System.Collections.Generic.List`1[System.String] EffectIndex=0 Target=0 SubOption=-1 ";

    /// <summary>The replay id of the first E line that names <paramref name="cardId"/>.</summary>
    private static string IdOf(IReadOnlyList<string> events, string cardId) =>
        events.First(e => e.StartsWith("E ", StringComparison.Ordinal) && e.Contains($" {cardId} ", StringComparison.Ordinal)).Split(' ')[1];
}
