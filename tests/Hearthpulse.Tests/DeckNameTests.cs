using System.Text;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Memory;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>
/// The deck panel is headed by the name the player gave the deck in the collection. Decks.log is the only place that says
/// it; the class stands in only for a game whose deck is not known, never the deck of an earlier game.
/// </summary>
public sealed class DeckNameTests : IDisposable
{
    private const long DeckId = 2774348185;
    private const string Name = "Тёмный жрец на воскрешениях";

    private static readonly CardDb Cards = MakeCards();
    private static readonly string Code = CodeOf(1);

    private readonly HearthstoneMemory _memory = new();
    private readonly GameSession _session;
    private DateTime _now = new(2026, 12, 22, 20, 0, 0, DateTimeKind.Utc);

    public DeckNameTests()
    {
        _session = new GameSession(HistoryStore.InMemory(), _memory)
        {
            Clock = () => _now,
            IsHearthstoneRunning = () => true,
            ReadsMemory = false,
            Cards = Cards,
        };
        _session.OnSessionStarted("Hearthstone_2026_12_22_19_00_00", new DateTime(2026, 12, 22, 19, 0, 0), attachedMidSession: false);
    }

    public void Dispose() => _memory.Dispose();

    [Fact]
    public void The_deck_picked_in_the_client_gives_its_name()
    {
        Decks(Block("20:00:00", "Finding Game With Deck:", Name));
        Game("20:00:20", "GT_RANKED", Drawn(1, 2, 3));

        Assert.Equal(Name, Title());
        Assert.True(View().DeckKnown);
    }

    /// <summary>The announcement carries the deck's id only: the list of the collection's decks names it.</summary>
    [Fact]
    public void A_deck_announced_without_a_name_is_named_from_the_collection_list()
    {
        Decks([.. Block("19:00:00", "Deck Contents Received:", Name), .. Block("20:00:00", "Finding Game With Deck:", null)]);
        Game("20:00:20", "GT_RANKED", Drawn(1, 2, 3));

        Assert.Equal(Name, Title());
    }

    [Fact]
    public void An_app_started_in_the_middle_of_a_match_names_its_deck()
    {
        Decks(Block("20:00:00", "Finding Game With Deck:", Name), catchingUp: true);
        Game("20:00:20", "GT_RANKED", Drawn(1, 2, 3, 4, 5, 6), catchingUp: true);

        Assert.Equal(Name, Title());
    }

    [Fact]
    public void An_arena_deck_has_the_name_the_client_gives_it()
    {
        Decks(Block("20:00:00", "Starting Arena Game With Deck:", "Подземье: жрец"));
        Game("20:00:20", "GT_UNDERGROUND_ARENA", Drawn(1, 2, 3));

        Assert.Equal("Подземье: жрец", Title());
    }

    /// <summary>A Brawl that deals the deck names none: neither the last game's deck nor its cards are shown for it.</summary>
    [Theory]
    [InlineData("HERO_09", false)]
    [InlineData("HERO_08", false)]
    [InlineData("HERO_09", true)]
    public void A_brawl_with_a_dealt_deck_is_headed_by_the_class_not_by_the_last_deck(string hero, bool startedMidMatch)
    {
        Decks(Block("20:00:00", "Finding Game With Deck:", Name), startedMidMatch);
        if (!startedMidMatch)
        {
            Game("20:00:20", "GT_RANKED", Drawn(1, 2, 3));
            End("20:10:00");
        }

        Game("20:40:00", "GT_TAVERNBRAWL", Drawn(31, 32, 33), startedMidMatch, hero);

        Assert.Equal(OverlayViewModel.ClassName(hero == "HERO_09" ? "PRIEST" : "MAGE"), Title());
        Assert.False(View().DeckKnown);
        Assert.All(View().Deck, row => Assert.DoesNotContain(row.CardId, Drawn(1, 2, 3)));
    }

    /// <summary>A reconnect writes a new game and names no deck; the player's cards agree with the last one, so it stays.</summary>
    [Fact]
    public void A_reconnected_game_keeps_its_deck()
    {
        Decks(Block("20:00:00", "Finding Game With Deck:", Name));
        Game("20:00:20", "GT_RANKED", Drawn(1, 2, 3));
        Game("20:25:00", "GT_RANKED", Drawn(1, 2, 3, 4, 5));

        Assert.Equal(Name, Title());
    }

    [Fact]
    public void A_deck_that_was_never_named_is_headed_by_the_class()
    {
        Game("20:00:20", "GT_RANKED", Drawn(1, 2, 3));

        Assert.Equal(OverlayViewModel.ClassName("PRIEST"), Title());
    }

    private void Decks(IReadOnlyList<string> lines, bool catchingUp = false) => _session.OnLines("Decks.log", lines, catchingUp);

    private static List<string> Block(string time, string heading, string? name)
    {
        List<string> content = [heading, .. name is null ? Array.Empty<string>() : ["### " + name], $"# Deck ID: {DeckId}", Code];
        return content.ConvertAll(c => $"I {time}.0000000 {c}");
    }

    private void Game(string time, string gameType, string[] drawn, bool catchingUp = false, string hero = "HERO_09")
    {
        List<string> lines =
        [
            "DebugPrintPower() - CREATE_GAME",
            "DebugPrintPower() -     GameEntity EntityID=1",
            "DebugPrintPower() -         tag=CARDTYPE value=GAME",
            "DebugPrintPower() -     Player EntityID=2 PlayerID=1 GameAccountId=[hi=144115198130930503 lo=11]",
            "DebugPrintPower() -         tag=CONTROLLER value=1",
            "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
            "DebugPrintPower() -         tag=HERO_ENTITY value=4",
            "DebugPrintPower() -     Player EntityID=3 PlayerID=2 GameAccountId=[hi=144115198130930503 lo=22]",
            "DebugPrintPower() -         tag=CONTROLLER value=2",
            "DebugPrintPower() -         tag=CARDTYPE value=PLAYER",
            $"DebugPrintGame() - GameType={gameType}",
            "DebugPrintGame() - FormatType=FT_WILD",
            "DebugPrintGame() - PlayerID=1, PlayerName=velox#21276",
            "DebugPrintGame() - PlayerID=2, PlayerName=UNKNOWN HUMAN PLAYER",
            $"DebugPrintPower() -     FULL_ENTITY - Creating ID=4 CardID={hero}",
            "DebugPrintPower() -         tag=CONTROLLER value=1",
            "DebugPrintPower() -         tag=CARDTYPE value=HERO",
            "DebugPrintPower() -         tag=ZONE value=PLAY",
        ];
        for (var i = 0; i < 30; i++)
        {
            lines.Add($"DebugPrintPower() -     FULL_ENTITY - Creating ID={10 + i} CardID=");
            lines.Add("DebugPrintPower() -         tag=CONTROLLER value=1");
            lines.Add("DebugPrintPower() -         tag=ZONE value=DECK");
        }

        for (var i = 0; i < drawn.Length; i++)
        {
            lines.Add($"DebugPrintPower() -     SHOW_ENTITY - Updating Entity={10 + i} CardID={drawn[i]}");
            lines.Add("DebugPrintPower() -         tag=ZONE value=HAND");
        }

        lines.Add("DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=TURN value=3");
        Power(time, lines, catchingUp);
    }

    private void End(string time) => Power(time, ["DebugPrintPower() - TAG_CHANGE Entity=GameEntity tag=STATE value=COMPLETE"], catchingUp: false);

    private void Power(string time, IEnumerable<string> lines, bool catchingUp) =>
        _session.OnLines("Power.log", lines.Select(l => $"D {time}.0000000 GameState.{l}").ToList(), catchingUp);

    private ConstructedView View()
    {
        _now = _now.AddSeconds(5);
        _session.OnTick();
        return Assert.IsType<ConstructedView>(_session.Current.Constructed);
    }

    private string Title()
    {
        _ = View();
        var model = new OverlayViewModel();
        model.Update(_session.Current, Cards, new AppSettings(), null);
        return model.DeckName;
    }

    private static string[] Drawn(params int[] cards) => [.. cards.Select(c => $"TST_{c:00}")];

    private static string CodeOf(int first) =>
        DeckString.Encode(Enumerable.Range(first, 30).ToDictionary(c => $"TST_{c:00}", _ => 1), "PRIEST", "Wild", Cards)!;

    private static CardDb MakeCards()
    {
        var json = new StringBuilder("""[{"id":"HERO_09","dbfId":813,"name":"Anduin","type":"HERO","cardClass":"PRIEST","collectible":true},{"id":"HERO_08","dbfId":637,"name":"Jaina","type":"HERO","cardClass":"MAGE","collectible":true}""");
        for (var i = 1; i <= 60; i++)
        {
            json.Append($$""",{"id":"TST_{{i:00}}","dbfId":{{60000 + i}},"name":"Card {{i:00}}","type":"MINION","cardClass":"NEUTRAL","rarity":"COMMON","cost":{{i % 8}},"collectible":true}""");
        }

        return CardDb.Parse("enUS", new MemoryStream(Encoding.UTF8.GetBytes(json.Append(']').ToString())));
    }
}
