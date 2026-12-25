using Hearthpulse.Core.Data;

namespace Hearthpulse.Core.Arena;

/// <summary>
/// Made-up Arena games for the <c>--render-ui</c> scenes of My Stats → Arena (the rewards chip and editor,
/// <c>docs/arena-rewards.md</c>): a finished 7–3 Hunter run with rewards and a Mage run still going. Dated before any
/// real game of a data copy (October 1, 2026), so lists of recent games keep the real ones on top.
/// </summary>
public static class ArenaRunsScene
{
    public const long FinishedDeckId = 990_001;

    public const long OngoingDeckId = 990_002;

    /// <summary>The finished run's and the Underground one's decks, of cards the Arena score knew then; the Mage run has none, as one played without Decks.log.</summary>
    private const string HunterDeck = "AAEBAR8UmfYFyPYFyoMG0IMGzI4Gzo4Gkb8G2cAGt8EG4MEGrpIHm6cHy7YH1+kHgPYHnfYHzP0Hp4gI0YgI84kIBd+OBvGcBoa/BvqyB9HDBwA=";

    private const string WarriorDeck = "AAEBAQcUn58EhqAEj9QEpfYFkPsFpPsFwpEGi5QGzpgG6JgG8ZwGhr8G4MEGy7YH0cMH1+kHm/cHp4gI84kItYsIBcqDBtCDBpKOBpG/BrzhBgA=";

    /// <summary>The finished run's rewards: 150 gold, 40 dust, a pack.</summary>
    public static ArenaRewards FinishedRewards { get; } = new(150, 40, 1, 0, 0);

    /// <summary>The finished run's key (<see cref="Stats.ArenaRun.Key"/>).</summary>
    public static string FinishedKey => "deck:" + FinishedDeckId.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Writes the runs (and the Underground one) with the finished run's rewards into a history, which must be a data
    /// copy. Every scene that adds the runs adds the rewards with them, so the chip does not depend on which scene ran
    /// first in that copy: a fresh copy once gave WPF "+ Add rewards" and Avalonia, run after it, 150/40/1.
    /// </summary>
    public static void AddTo(HistoryStore history, bool underground = true)
    {
        foreach (var game in underground ? Games().Concat(UndergroundGames()) : Games())
        {
            history.Add(game);
        }

        history.SetArenaRewards(FinishedKey, FinishedRewards);
    }

    /// <summary>The games, oldest first.</summary>
    public static IReadOnlyList<GameRecord> Games()
    {
        var start = new DateTime(2026, 10, 1, 18, 0, 0, DateTimeKind.Local);
        string[] hunter = ["Win", "Win", "Loss", "Win", "Win", "Win", "Loss", "Win", "Win", "Loss"];
        string[] mage = ["Win", "Loss", "Win"];
        return hunter.Select((r, i) => Game(r, "HUNTER", FinishedDeckId, start.AddMinutes(12 * i), HunterDeck))
            .Concat(mage.Select((r, i) => Game(r, "MAGE", OngoingDeckId, start.AddDays(1).AddMinutes(12 * i))))
            .ToList();
    }

    /// <summary>An Underground Arena run in progress (Warrior, 3–2): the Arena page's second tab.</summary>
    public static IReadOnlyList<GameRecord> UndergroundGames()
    {
        var start = new DateTime(2026, 10, 3, 18, 0, 0, DateTimeKind.Local);
        string[] warrior = ["Win", "Loss", "Win", "Win", "Loss"];
        return warrior.Select((r, i) => Game(r, "WARRIOR", UndergroundDeckId, start.AddMinutes(12 * i), WarriorDeck) with { GameType = "GT_UNDERGROUND_ARENA", OpponentClass = "PRIEST" }).ToList();
    }

    private const long UndergroundDeckId = 3_300_003;

    private static GameRecord Game(string result, string playerClass, long deckId, DateTime started, string? deckCode = null) => new()
    {
        Key = $"render-arena-{deckId}-{started.Ticks}",
        StartedAt = started,
        EndedAt = started.AddMinutes(10),
        Mode = "Arena",
        GameType = "GT_ARENA",
        Format = "FT_WILD",
        Result = result,
        Turns = 9,
        PlayerClass = playerClass,
        OpponentClass = "WARRIOR",
        DeckId = deckId,
        DeckCode = deckCode,
    };
}
