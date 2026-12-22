using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Migration;
using Hearthpulse.Core.Share;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Tests;

/// <summary>
/// What Home can show, on made-up games: a board on the stage, cards on the stage, a new player's first steps; in each the
/// setup warning, the ladder session and the offer of another tracker's games.
/// </summary>
internal static class HomeScenes
{
    public const string Board = "board";
    public const string Cards = "cards";
    public const string NewPlayer = "new";

    private static readonly DateTime Day = DateTime.Today.AddDays(-1);

    public static IReadOnlyList<MigrationFound> OtherTrackers { get; } =
        [new(MigrationSource.Hdt, "hdt", 1204, 37), new(MigrationSource.Firestone, "firestone", 0, 0, Counted: false)];

    public static LiveSnapshot Live => LiveSnapshot.Empty with { Ladder = WidgetScene.Ladder(DateTime.Now), LogConfigMissing = ["Power", "Zone"] };

    /// <summary>The last of them is the stage's.</summary>
    public static IReadOnlyList<GameRecord> Games(string scene) => scene switch
    {
        Board => [Ranked(1, "Win"), Ranked(2, "Loss"), Battlegrounds(3, duos: true), Battlegrounds(4, duos: false), Battlegrounds(5, duos: false)],
        Cards => [Battlegrounds(1, duos: false), Ranked(2, "Win"), Ranked(3, "Loss")],
        _ => [],
    };

    private static GameRecord Battlegrounds(int hour, bool duos) => BoardShareScene.Game(duos, minions: 7) with
    {
        Key = $"home-{hour}", StartedAt = Day.AddHours(hour), EndedAt = Day.AddHours(hour).AddMinutes(24), Source = "home", HeroCardId = "HERO_08",
    };

    private static GameRecord Ranked(int hour, string result) => new()
    {
        Key = $"home-{hour}", StartedAt = Day.AddHours(hour), EndedAt = Day.AddHours(hour).AddMinutes(12), Source = "home",
        Mode = "Ranked", GameType = "GT_RANKED", Format = "FT_STANDARD", PlayerName = "Tester", OpponentName = "Rival", HeroCardId = "HERO_08", PlayerClass = "MAGE",
        OpponentHeroCardId = "HERO_09", OpponentClass = "PRIEST", Result = result, Turns = 9, DeckName = "Mage", Rank = "Diamond 5", RankStarLevel = 46,
        DeckCode = DeckString.Encode(new Dictionary<string, int>(StringComparer.Ordinal) { ["CA_C"] = 2, ["CA_E"] = 2, ["CA_L"] = 1 }, "MAGE", "FT_STANDARD", CollectionPageFixture.Cards),
        CardsPlayed = GameCards.TurnsJson([.. new[] { "CA_C", "CA_R", "CA_E", "CA_L", "TI_C", "VA_C", "COIN_CARD" }.Select((id, i) => new CardTurn(id, i + 1))]),
    };
}
