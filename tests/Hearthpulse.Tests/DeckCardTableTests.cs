using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Collection;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Decks;

namespace Hearthpulse.Tests;

/// <summary>
/// The deck page's "Card performance" table and its collection block as the shared view model builds them: the table lists
/// the cards that were in hand often enough, best against the deck first, and says why it is empty; the block lists the
/// first missing cards and keeps the rest in its help text.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class DeckCardTableTests : IDisposable
{
    private readonly string _db = TestDataFolder.Scratch("hp-deck-card-table") + ".db";
    private readonly HistoryStore _history;
    private readonly CardDb _cards = DeckCardsSceneTests.SceneCards();

    public DeckCardTableTests()
    {
        _history = TestHistory.At(_db);
        Loc.Instance.SetLanguage(Loc.English);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        TestDataFolder.TryDelete(_db);
    }

    // ------------------------------------------------------------------------------------------ the card table

    [Fact]
    public void The_table_lists_the_cards_that_were_in_hand_often_enough_and_opens_on_the_widest_gap() => WithContext(context =>
    {
        var family = DeckCardsScene.Build(_cards)!;
        var page = Built(family, context);

        // 17 cards in the deck, two of them in hand too rarely to judge: the table keeps the other fifteen.
        Assert.Equal(17, page.CardRows.Count);
        var rows = page.PerformanceRows;
        Assert.Equal(15, rows.Count);
        Assert.All(rows, r => Assert.False(r.FewDrawn));
        Assert.Equal("VsDeck", page.CardsSort.Column);

        // The best against the deck first, the worst last, a win rate lower at every step.
        Assert.Equal(rows.OrderByDescending(r => r.Numbers.DrawnWinRate).Select(r => r.CardId), rows.Select(r => r.CardId));
        var (best, worst) = (rows[0], rows[^1]);
        Assert.True(best.VsDeckUp && !best.VsDeckDown);
        Assert.True(worst.VsDeckDown && !worst.VsDeckUp);
        Assert.StartsWith("+", best.VsDeck, StringComparison.Ordinal);
        Assert.StartsWith("−", worst.VsDeck, StringComparison.Ordinal);
        Assert.Equal("\U000F0535", best.VsDeckGlyph);
        Assert.Equal("\U000F0533", worst.VsDeckGlyph);
        Assert.Equal(Loc.T("Deck.Cards.VsDeckUp"), best.VsDeckTip);
        Assert.Equal(Loc.T("Deck.Cards.VsDeckDown"), worst.VsDeckTip);

        // A card near the deck's win rate has no arrow and no tip, and its number is the points as printed.
        var between = rows.First(r => r.VsDeckSign == 0);
        Assert.Equal(string.Empty, between.VsDeckGlyph);
        Assert.Null(between.VsDeckTip);
        Assert.Equal(between.Numbers.VsDeck, DeckDetails.Points(between.Numbers.DrawnWinRate, DeckDetails.CardBaseline(family.Games)));

        // The line over it: what it is for, and the win rate it is measured against; the line under it: the two cards left out.
        var baseline = DeckDetails.CardBaseline(family.Games)!.Value.ToString("P0", CultureInfo.CurrentCulture);
        Assert.Equal(Loc.T("Deck.Cards.Intro") + " " + Loc.F("Deck.Cards.Baseline", baseline), page.CardsIntro);
        Assert.Equal(string.Empty, page.CardsEmpty);
        Assert.Equal(Loc.P("Deck.Cards.Hidden", 2, DeckDetails.SmallSample), page.CardsFootnote);
    });

    [Fact]
    public void A_win_rate_over_too_few_plays_is_not_given()
    {
        var rows = WithBuilt(DeckCardsScene.Build(_cards)!, page => page.PerformanceRows.ToList());

        // Every listed card was in hand five times or more; "if played" is a dash under five plays and a rate from five.
        Assert.All(rows, r => Assert.True(r.Numbers.Drawn >= DeckDetails.SmallSample));
        Assert.All(rows, r => Assert.Equal(r.Numbers.PlayedWinRate is null, r.PlayedWinRate == "—"));
    }

    [Fact]
    public void Every_column_head_sorts_the_table() => WithContext(context =>
    {
        var page = Built(DeckCardsScene.Build(_cards)!, context);

        // The card column from the cheapest, then the most games first, then back to the widest gap.
        page.CardsSort.Toggle("Card");
        var costs = page.PerformanceRows.Select(r => r.Cost).ToList();
        Assert.Equal(costs.Order().ToList(), costs);

        page.CardsSort.Toggle("Drawn");
        var games = page.PerformanceRows.Select(r => r.Numbers.Drawn).ToList();
        Assert.Equal(games.OrderDescending().ToList(), games);

        page.CardsSort.Toggle("VsDeck");
        Assert.True(page.PerformanceRows[0].VsDeckUp);
        Assert.True(page.PerformanceRows[^1].VsDeckDown);
        Assert.Equal(15, page.PerformanceRows.Count);
    });

    [Fact]
    public void Games_without_saved_cards_leave_an_empty_table_that_says_so() => WithContext(context =>
    {
        var bare = FamilyOf(DeckCardsScene.Build(_cards)!.Games.Select(Bare));
        var page = Built(bare, context);

        Assert.Empty(page.PerformanceRows);
        Assert.Equal(Loc.T("Deck.Cards.NoData"), page.CardsEmpty);
        Assert.Equal(Loc.T("Deck.Cards.Intro"), page.CardsIntro);
        Assert.Equal(string.Empty, page.CardsFootnote);
    });

    [Fact]
    public void A_deck_with_too_few_games_says_how_many_a_card_needs() => WithContext(context =>
    {
        var few = FamilyOf(DeckCardsScene.Build(_cards)!.Games.Take(DeckDetails.SmallSample - 1));
        var page = Built(few, context);

        // The cards are known, none was in hand five times: no table, and the reason in numbers.
        Assert.NotEmpty(page.CardRows);
        Assert.Empty(page.PerformanceRows);
        Assert.Equal(Loc.P("Deck.Cards.TooFew", DeckDetails.SmallSample), page.CardsEmpty);
        Assert.Equal(string.Empty, page.CardsFootnote);
        Assert.StartsWith(Loc.T("Deck.Cards.Intro"), page.CardsIntro, StringComparison.Ordinal);
    });

    [Fact]
    public void When_only_some_games_saved_their_cards_the_line_over_the_table_says_whose_win_rate_it_is() => WithContext(context =>
    {
        // Fifteen games, the first five without card data: the deck win rate the table is measured against is the other ten's.
        var games = DeckCardsScene.Build(_cards)!.Games.Take(15).Select((g, i) => i < 5 ? Bare(g) : g).ToList();
        var page = Built(FamilyOf(games), context);

        var baseline = DeckDetails.CardBaseline(games)!.Value.ToString("P0", CultureInfo.CurrentCulture);
        Assert.Equal(Loc.T("Deck.Cards.Intro") + " " + Loc.P("Deck.Cards.BaselineData", 10, baseline), page.CardsIntro);
    });

    // ------------------------------------------------------------------------------------------ the collection block

    [Fact]
    public void The_collection_block_lists_the_first_missing_cards_and_keeps_the_rest_in_its_help_text() => WithContext(_ =>
    {
        // Eight epics missing, 400 dust each, 100 000 dust at hand: five lines, "and 3 more cards", the rest as help.
        var cards = CardDb.Parse("enUS", new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
            new object[] { new { id = "HERO_08", dbfId = 637, name = "Jaina", set = "HERO_SKINS", type = "HERO", cardClass = "MAGE" } }
                .Concat(Enumerable.Range(0, 8).Select(i => new
                {
                    id = $"MISSING_{i}", dbfId = 2000 + i, name = $"Missing card {i}", rarity = "EPIC", set = "TITANS", type = "MINION", cost = 3, collectible = true,
                }))))));
        var code = DeckString.Encode(Enumerable.Range(0, 8).ToDictionary(i => $"MISSING_{i}", _ => 1, StringComparer.Ordinal), "MAGE", "Standard", cards)!;
        var vm = new MainViewModel(_history, new AppSettings(), TestDataFolder.App) { CollectionReadable = true };
        vm.SetCards(cards);
        vm.SetCollection(new CardCollection(new Dictionary<string, OwnedCopies>(StringComparer.Ordinal), 100_000, new DateTime(2026, 11, 14, 9, 30, 0, DateTimeKind.Utc)) { Confirmed = true });
        vm.OpenSampleDeck(FamilyOf(code));
        var page = vm.DeckPage;

        var build = page.Collection.Build!;
        Assert.Equal(8, build.Missing.Count);
        Assert.Equal(build.Missing.Take(DeckDetailsViewModel.MissingShown), page.CollectionMissing);
        Assert.Equal(Loc.P("Deck.Collection.More", 3), page.CollectionMore);
        Assert.All(build.Missing, m => Assert.Contains(m.Line, page.CollectionHelp, StringComparison.Ordinal));
        Assert.Contains(build.Name, page.CollectionHelp, StringComparison.Ordinal);
        Assert.Contains(build.Total, page.CollectionHelp, StringComparison.Ordinal);
        Assert.Contains(vm.CollectionStatus, page.CollectionHelp, StringComparison.Ordinal);

        // No collection, no label: nothing of it is left.
        vm.SetCollection(null);
        Assert.False(page.Collection.HasBuild);
        Assert.Empty(page.CollectionMissing);
        Assert.Equal(string.Empty, page.CollectionMore);
        Assert.Equal(string.Empty, page.CollectionHelp);
    });

    [Fact]
    public void A_deck_with_a_few_missing_cards_lists_them_all_and_counts_no_more() => WithContext(_ =>
    {
        var vm = new MainViewModel(_history, new AppSettings(), TestDataFolder.App) { CollectionReadable = true };
        vm.SetCards(CollectionFixture.Cards);
        vm.SetCollection(CollectionFixture.Collection());
        vm.OpenSampleDeck(FamilyOf(CollectionFixture.NeedsDust));

        var page = vm.DeckPage;
        Assert.Equal(page.Collection.Build!.Missing, page.CollectionMissing);
        Assert.Equal(string.Empty, page.CollectionMore);
        Assert.Contains(page.Collection.Build.Tip, page.CollectionHelp, StringComparison.Ordinal);
    });

    // ------------------------------------------------------------------------------------------ helpers

    private static GameRecord Bare(GameRecord game) => game with { Mulligan = null, CardsDrawn = null, CardsPlayed = null };

    private static DeckFamily FamilyOf(IEnumerable<GameRecord> games) =>
        DeckFamilies.Build(DeckFamilies.Versions(games.ToList()), []).Single();

    private static DeckFamily FamilyOf(string deckCode) => FamilyOf([new GameRecord
    {
        Key = "deck-card-table-" + Guid.NewGuid().ToString("N"),
        StartedAt = new DateTime(2026, 11, 14, 10, 0, 0, DateTimeKind.Local),
        EndedAt = new DateTime(2026, 11, 14, 10, 8, 0, DateTimeKind.Local),
        Mode = "Ranked",
        GameType = "GT_RANKED",
        Format = "FT_STANDARD",
        Result = "Win",
        PlayerClass = "MAGE",
        OpponentClass = "WARRIOR",
        DeckName = "Sample Mage",
        DeckCode = deckCode,
    }]);

    /// <summary>The deck page of <paramref name="family"/>, opened the way the render check opens it and built: the build's result is taken from the context by hand.</summary>
    private DeckDetailsViewModel Built(DeckFamily family, QueueContext context)
    {
        var vm = new MainViewModel(_history, new AppSettings(), TestDataFolder.App);
        vm.SetCards(_cards);
        vm.OpenSampleDeck(family);
        Assert.True(vm.DeckOpen);
        context.RunUntil(() => vm.DeckPage.CardsIntro.Length > 0);
        return vm.DeckPage;
    }

    private T WithBuilt<T>(DeckFamily family, Func<DeckDetailsViewModel, T> read)
    {
        T? result = default;
        WithContext(context => result = read(Built(family, context)));
        return result!;
    }

    private static void WithContext(Action<QueueContext> body)
    {
        var before = SynchronizationContext.Current;
        var context = new QueueContext();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            body(context);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    /// <summary>A synchronization context the test runs by hand, as a UI thread runs its queue; a wait is bounded only so that a hang ends.</summary>
    private sealed class QueueContext : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _posted = [];

        public override void Post(SendOrPostCallback d, object? state) => _posted.Add((d, state));

        public void RunUntil(Func<bool> done)
        {
            while (!done())
            {
                Assert.True(_posted.TryTake(out var work, TimeSpan.FromSeconds(30)), "nothing was posted to the context");
                work.Callback(work.State);
            }
        }
    }
}
