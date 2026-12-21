using System.Text.Json;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Data;

namespace Hearthpulse.Core.Share;

/// <summary>
/// Made-up Battlegrounds games for the final board picture's render scenes (<c>--render-ui</c>, group <c>sharecards</c>)
/// and its visual baseline frame: solo or Duos, a full board of seven or two minions, saved as a History row saves it
/// (<c>GameRecord.FinalBoard</c>). The board has buffed and golden minions, four-digit stats and every keyword mark.
/// </summary>
public static class BoardShareScene
{
    /// <summary>The board, left to right: card id, attack, health, golden, keywords.</summary>
    private static readonly (string Id, int Attack, int Health, bool Golden, FaceMarks Marks)[] Board =
    [
        ("BG21_004", 46, 52, false, FaceMarks.Taunt | FaceMarks.DivineShield),
        ("BG20_104", 574, 527, false, FaceMarks.Windfury),
        ("BG28_583", 1_383, 1_105, false, FaceMarks.DivineShield | FaceMarks.Reborn),
        ("BG35_431", 92, 106, true, FaceMarks.MegaWindfury),
        ("BG26_175", 326, 354, false, FaceMarks.DivineShield),
        ("BG19_010", 71, 188, true, FaceMarks.Venomous),
        ("BG22_403", 184, 202, false, FaceMarks.Stealth),
    ];

    /// <summary>
    /// A game with the first <paramref name="minions"/> of the board (1 to 7): solo, second of eight and +60 rating; Duos,
    /// third of four and −39.
    /// </summary>
    public static GameRecord Game(bool duos, int minions)
    {
        var board = Board.Take(Math.Clamp(minions, 1, Board.Length))
            .Select(m => new Dictionary<string, object>
            {
                ["id"] = m.Id,
                ["atk"] = m.Attack,
                ["hp"] = m.Health,
                ["gold"] = m.Golden,
                ["marks"] = MinionFaces.TagsOf(m.Marks),
            });
        var started = new DateTime(2026, 1, 15, 19, 30, 0);
        return new GameRecord
        {
            Key = $"scene-board-{(duos ? "duos" : "solo")}-{minions}",
            StartedAt = started,
            EndedAt = started.AddMinutes(24),
            Mode = duos ? "Duos" : "Battlegrounds",
            GameType = duos ? "GT_BATTLEGROUNDS_DUO" : "GT_BATTLEGROUNDS",
            PlayerName = "Tester",
            HeroCardId = "TB_BaconShop_HERO_41",
            PlayerClass = "NEUTRAL",
            Result = duos ? "Loss" : "Win",
            Placement = duos ? 3 : 2,
            RatingBefore = duos ? 6560 : 6500,
            RatingAfter = duos ? 6521 : 6560,
            Turns = 13,
            TavernTier = 6,
            FinalBoard = JsonSerializer.Serialize(board),
            Source = "scene",
        };
    }

    /// <summary>The render scenes by PNG name: solo and Duos, each with a full board and with two minions.</summary>
    public static IReadOnlyList<(string Name, GameRecord Game)> Scenes { get; } =
    [
        ("share-board-solo-7", Game(duos: false, minions: 7)),
        ("share-board-solo-2", Game(duos: false, minions: 2)),
        ("share-board-duos-7", Game(duos: true, minions: 7)),
        ("share-board-duos-2", Game(duos: true, minions: 2)),
    ];
}
