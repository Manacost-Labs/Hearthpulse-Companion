using System.Text.Json;
using Hearthpulse.Core.Api;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Stats;

namespace Hearthpulse.Tests;

/// <summary>
/// Tavern Brawl by class (<c>docs/brawl.md</c>, plan stage 4): HSGuru's archetypes summed into classes, the games of the
/// Brawl played last by scenario, and the scenario kept in History.
/// </summary>
public sealed class BrawlStatsTests
{
    private const string Answer = """
        {"rank":"all","total_games":10000,"items":[
          {"archetype":"Priest","winrate":60.0,"popularity":10.0,"games":1000},
          {"archetype":"C'Thun Priest","winrate":70.0,"popularity":30.0,"games":3000},
          {"archetype":"STD Zoolock","winrate":50.0,"popularity":20.0,"games":2000},
          {"archetype":"Rainbow DK","winrate":64.5,"popularity":5.0,"games":500},
          {"archetype":"Big Tree","winrate":40.0,"popularity":3.0,"games":300},
          {"archetype":"","winrate":40.0,"games":10},
          {"archetype":"Mage","winrate":null,"games":10}
        ]}
        """;

    [Fact]
    public void Archetypes_are_summed_into_classes_weighted_by_games()
    {
        using var doc = JsonDocument.Parse(Answer);
        var meta = HearthpulseData.ParseBrawlMeta(doc.RootElement);

        Assert.Equal(["PRIEST", "WARLOCK", "DEATHKNIGHT"], meta.Classes.Select(c => c.Class));
        var priest = meta.Classes[0];
        Assert.Equal(4000, priest.Games);
        Assert.Equal((0.60 * 1000 + 0.70 * 3000) / 4000, priest.WinRate, 6);
        Assert.Equal(0.40, priest.Popularity, 6);
        // The unclassed archetype, the nameless one and the one without a win rate.
        Assert.Equal(320, meta.OtherGames);
        Assert.Equal(10000, meta.TotalGames);
    }

    [Fact]
    public void A_broken_answer_reads_as_no_data()
    {
        using var doc = JsonDocument.Parse("""{"items":"nope"}""");
        Assert.False(HearthpulseData.ParseBrawlMeta(doc.RootElement).HasData);
        using var empty = JsonDocument.Parse("null");
        Assert.Same(BrawlMeta.Empty, HearthpulseData.ParseBrawlMeta(empty.RootElement));
    }

    private static GameRecord Brawl(string key, int? scenario, DateTime started, string playerClass, string result = "Win") => new()
    {
        Key = key,
        StartedAt = started,
        EndedAt = started.AddMinutes(8),
        Mode = "Brawl",
        GameType = "GT_TAVERNBRAWL",
        PlayerClass = playerClass,
        OpponentClass = "MAGE",
        Result = result,
        Turns = 7,
        ScenarioId = scenario,
    };

    [Fact]
    public void The_latest_brawl_is_the_scenario_played_last_and_history_keeps_it()
    {
        var store = HistoryStore.InMemory();
        var monday = new DateTime(2026, 10, 26, 18, 0, 0, DateTimeKind.Utc);
        Assert.True(store.Add(Brawl("old-1", 3001, monday, "PRIEST")));
        Assert.True(store.Add(Brawl("old-2", null, monday.AddHours(1), "PRIEST")));
        Assert.True(store.Add(Brawl("new-1", 3002, monday.AddDays(7), "MAGE")));
        Assert.True(store.Add(Brawl("new-2", 3002, monday.AddDays(7).AddHours(1), "MAGE", "Loss")));
        Assert.True(store.Add(Brawl("new-3", 3002, monday.AddDays(7).AddHours(2), "ROGUE", GameRecord.AbandonedResult)));

        var games = store.Recent(1000, "Brawl");
        Assert.Equal(3002, games.First(g => g.Key == "new-1").ScenarioId);
        Assert.Null(games.First(g => g.Key == "old-2").ScenarioId);

        var latest = BrawlStats.LatestBrawl(games);
        Assert.Equal(["new-1", "new-2"], latest.Select(g => g.Key).Order(StringComparer.Ordinal));
        var mage = Assert.Single(ConstructedStats.ByPlayerClass(latest));
        Assert.Equal(new WinLoss(2, 1, 1), mage.Record);
    }

    [Fact]
    public void A_brawl_that_comes_back_later_counts_only_its_own_run()
    {
        // Review M1: 3002, then 3003, then 3002 again weeks later: only the last run of 3002.
        var week = new DateTime(2026, 10, 5, 18, 0, 0, DateTimeKind.Utc);
        GameRecord[] games =
        [
            Brawl("a1", 3002, week, "PRIEST"),
            Brawl("a2", 3002, week.AddHours(1), "PRIEST"),
            Brawl("b1", 3003, week.AddDays(7), "MAGE"),
            Brawl("c1", 3002, week.AddDays(21), "ROGUE"),
            Brawl("c2", 3002, week.AddDays(21).AddHours(1), "ROGUE", "Loss"),
        ];

        Assert.Equal(["c1", "c2"], BrawlStats.LatestBrawl(games).Select(g => g.Key).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Only_the_tavern_brawl_picks_the_scenario()
    {
        // Review m4: a friendly or another Brawl mode played later does not take over the table.
        var day = new DateTime(2026, 11, 2, 18, 0, 0, DateTimeKind.Utc);
        GameRecord[] games =
        [
            Brawl("t1", 3002, day, "PRIEST"),
            Brawl("friend", 9001, day.AddHours(1), "MAGE") with { GameType = "GT_FSG_BRAWL_VS_FRIEND" },
        ];

        Assert.Equal(["t1"], BrawlStats.LatestBrawl(games).Select(g => g.Key));
    }

    [Fact]
    public void A_scenario_found_later_fills_the_saved_game()
    {
        var store = HistoryStore.InMemory();
        var started = new DateTime(2026, 11, 2, 18, 0, 0, DateTimeKind.Utc);
        Assert.True(store.Add(Brawl("g", null, started, "PRIEST")));
        var old = Assert.Single(store.Recent(10, "Brawl"));
        Assert.Null(old.ScenarioId);
        Assert.True(store.FillMissingFields(Brawl("g", 3003, started, "PRIEST")));
        Assert.Equal(3003, Assert.Single(store.Recent(10, "Brawl")).ScenarioId);
        Assert.Empty(BrawlStats.LatestBrawl([]));
    }

    [Fact]
    public void Brawl_decks_validate_codes_strip_format_prefixes_and_sort_by_games()
    {
        var rogueCode = ManacostArticlesTests.SampleDeckCode(heroDbf: 930, cardDbf: 55);
        var priestCode = ManacostArticlesTests.SampleDeckCode(heroDbf: 813, cardDbf: 56);
        using var doc = JsonDocument.Parse($$"""
            {"items":[
              {"title":"STD Ayaya Rogue","class":"ROGUE","deck_code":"{{rogueCode}}","win_rate":62.5,"games":120},
              {"title":"XL STD Control Priest","class":"","deck_code":"{{priestCode}}","win_rate":68.0,"games":340},
              {"title":"Duplicate Priest","class":"PRIEST","deck_code":"{{priestCode}}","win_rate":50.0,"games":10},
              {"title":"Broken Deck","class":"MAGE","deck_code":"invalid","win_rate":75.0,"games":999}
            ]}
            """);

        var decks = HearthpulseData.ParseBrawlDecks(doc.RootElement);
        Assert.Equal(2, decks.Count);
        Assert.Equal(("Control Priest", "PRIEST", priestCode, 340), (decks[0].Title, decks[0].Class, decks[0].Code, decks[0].Games));
        Assert.Equal(0.68, decks[0].WinRate!.Value, 4);
        Assert.Equal(("Ayaya Rogue", "ROGUE", rogueCode, 120), (decks[1].Title, decks[1].Class, decks[1].Code, decks[1].Games));
        Assert.Equal(0.625, decks[1].WinRate!.Value, 4);
    }
}
