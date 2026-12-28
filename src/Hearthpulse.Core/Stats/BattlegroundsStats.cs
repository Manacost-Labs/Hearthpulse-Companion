using System.Runtime.CompilerServices;
using System.Text.Json;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Data;

namespace Hearthpulse.Core.Stats;

/// <summary>A minion of a saved final board.</summary>
public sealed record BgBoardMinion(string CardId, int Attack, int Health, bool Golden, FaceMarks Marks = FaceMarks.None);

/// <summary>One saved combat, from the player's side.</summary>
public sealed record BgCombatResult(int Turn, string Result, string OpponentHeroCardId, int DamageTaken, int DamageDealt);

/// <summary>Saved hero damage prediction for the fights one side won: mean, 80 % interval, worst case.</summary>
public sealed record BgDamageRange(double Mean, int Low, int High, int Max)
{
    public bool Covers(int damage) => damage >= Low && damage <= High;
}

/// <summary>The simulator's saved prediction for one combat (<see cref="GameRecord.CombatOdds"/>).</summary>
public sealed record BgCombatPrediction(int Turn, double Win, double Tie, double Loss, BgDamageRange? Taken, BgDamageRange? Dealt)
{
    /// <summary>The most likely result: Win, Loss or Tie.</summary>
    public string Likely => Win >= Loss && Win >= Tie ? "Win" : Loss >= Tie ? "Loss" : "Tie";
}

/// <summary>
/// How the simulator's predictions held up against what happened. <see cref="ResultHits"/>: the most likely result was the
/// real one. <see cref="DamageHits"/>: of the fights won or lost with seen damage, the damage fell inside the predicted
/// 80 % interval for that result.
/// </summary>
public sealed record BgSimAccuracy(int Fights, int ResultHits, int DamageFights, int DamageHits)
{
    public double? ResultRate => Fights > 0 ? ResultHits / (double)Fights : null;

    public double? DamageRate => DamageFights > 0 ? DamageHits / (double)DamageFights : null;
}

/// <summary>Header numbers of the Battlegrounds page.</summary>
/// <param name="PlacementCounts">Games per final place, index 0 = 1st (8 places solo, 4 teams in Duos).</param>
/// <param name="Timeline">The same rating points used by the chart and by the change over the period.</param>
public sealed record BgSummary(int Games, int? HighestRating, double? AveragePlacement, TimeSpan TimePlayed, IReadOnlyList<int> PlacementCounts, IReadOnlyList<BgRatingPoint> Timeline)
{
    /// <summary>The line's end less its start, including games whose rating was not read.</summary>
    public int? NetRating => Timeline switch
    {
        [] or [{ Game.RatingBefore: not > 0 }] => null,
        [var first, ..] => Timeline[^1].Rating - (first.Game.RatingBefore is > 0 and var before ? before : first.Rating),
    };
}

/// <summary>A game on the rating chart: the rating after it and its change, when known.</summary>
public sealed record BgRatingPoint(GameRecord Game, int Rating, int? Delta);

/// <summary>Community numbers to compare a hero with ("vs Global"); a part the source lacks is null.</summary>
public sealed record BgHeroGlobal(double AveragePlacement, IReadOnlyList<double>? PlacementShares, IReadOnlyDictionary<int, double>? CombatWinRate, double? PickRate);

/// <summary>The player's results with one hero (skins count as their hero).</summary>
/// <param name="CombatWinRate">Share of combats won per turn, for turns with at least one saved combat.</param>
/// <param name="PickRate">Picked over offered, among games that saved the hero offer; null without such games.</param>
public sealed record BgHeroStats(
    string HeroCardId,
    int Games,
    int? NetRating,
    double AveragePlacement,
    IReadOnlyList<int> PlacementCounts,
    IReadOnlyDictionary<int, double> CombatWinRate,
    double? PickRate,
    int Offered,
    BgHeroGlobal? Global);

public enum BgHeroSort
{
    Games,
    AveragePlacement,
    NetRating,
    PickRate,
}

/// <summary>Pure aggregates over saved Battlegrounds games for the My Stats page.</summary>
public static class BattlegroundsStats
{
    /// <summary>Finished games of one Battlegrounds mode ("Battlegrounds" or "Duos") with a known place.</summary>
    public static bool IsGame(GameRecord game, bool duos) =>
        game.Mode == (duos ? "Duos" : "Battlegrounds") && game.Placement > 0;

    public static BgSummary Summary(IReadOnlyList<GameRecord> games, bool duos)
    {
        var places = new int[duos ? 4 : 8];
        var highest = 0;
        var placed = 0;
        long placeSum = 0;
        foreach (var game in games)
        {
            highest = Math.Max(highest, Math.Max(game.RatingBefore.GetValueOrDefault(), game.RatingAfter.GetValueOrDefault()));
            if (game.Placement <= 0)
            {
                continue;
            }

            placed++;
            placeSum += game.Placement;
            if (game.Placement <= places.Length)
            {
                places[game.Placement - 1]++;
            }
        }

        return new BgSummary(
            games.Count,
            highest > 0 ? highest : null,
            placed > 0 ? (double)placeSum / placed : null,
            StatsFilter.TimePlayed(games),
            places,
            RatingTimeline(games));
    }

    /// <summary>
    /// Rating after each game, oldest first. A game whose rating after was not read takes the next game's rating
    /// before (nothing else changes the rating in between).
    /// </summary>
    public static IReadOnlyList<BgRatingPoint> RatingTimeline(IReadOnlyList<GameRecord> games)
    {
        var ordered = games.OrderBy(g => g.StartedAt).ToList();
        var points = new List<BgRatingPoint>();
        for (var i = 0; i < ordered.Count; i++)
        {
            var game = ordered[i];
            var after = game.RatingAfter ?? (i + 1 < ordered.Count ? ordered[i + 1].RatingBefore : null);
            if (after is not > 0)
            {
                continue;
            }

            points.Add(new BgRatingPoint(game, after.Value, game.RatingBefore is > 0 and var before ? after.Value - before : null));
        }

        return points;
    }

    public static IReadOnlyList<BgBoardMinion> FinalBoard(GameRecord game)
    {
        if (string.IsNullOrEmpty(game.FinalBoard)) return [];

        var minions = new List<BgBoardMinion>(7);
        ReadBoard(game.FinalBoard, minions);
        return minions;
    }

    // A mode or period switch reuses immutable history rows. Cache only two numbers for the lifetime of a row.
    private sealed record BoardSummary(int Count, long Strength);

    private static readonly ConditionalWeakTable<GameRecord, BoardSummary> Boards = new();

    private static BoardSummary? BoardOf(GameRecord game) =>
        string.IsNullOrEmpty(game.FinalBoard) ? null : Boards.GetValue(game, static g => ReadBoard(g.FinalBoard!, null));

    // The strongest board and the chart need the same valid minions. Only a visible board needs ids, marks and faces.
    private static BoardSummary ReadBoard(string json, List<BgBoardMinion>? minions)
    {
        var count = 0;
        long strength = 0;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return new BoardSummary(0, 0);

            foreach (var m in doc.RootElement.EnumerateArray())
            {
                if (m.ValueKind != JsonValueKind.Object || !m.TryGetProperty("id"u8, out var id)
                    || id.ValueKind != JsonValueKind.String || id.ValueEquals(""u8)) continue;

                var attack = Int(m, "atk");
                var health = Int(m, "hp");
                count++;
                strength += (long)attack + health;
                minions?.Add(new BgBoardMinion(id.GetString()!, attack, health,
                    m.TryGetProperty("gold"u8, out var gold) && gold.ValueKind == JsonValueKind.True, Marks(m)));
            }
        }
        catch (JsonException)
        {
            return new BoardSummary(0, 0);
        }

        return new BoardSummary(count, strength);
    }

    public static int BoardSize(GameRecord game) => BoardOf(game)?.Count ?? 0;

    /// <summary>The most attack and health together, with the later game winning a tie. Null without a saved board.</summary>
    public static GameRecord? StrongestBoard(IEnumerable<GameRecord> games)
    {
        GameRecord? best = null;
        long strength = 0;
        foreach (var game in games)
        {
            if (BoardOf(game) is not { Count: > 0 } board)
            {
                continue;
            }

            if (best is null || board.Strength > strength || (board.Strength == strength && game.StartedAt > best.StartedAt))
            {
                best = game;
                strength = board.Strength;
            }
        }

        return best;
    }

    public static IReadOnlyList<BgCombatResult> Combats(GameRecord game)
    {
        if (string.IsNullOrEmpty(game.CombatResults))
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(game.CombatResults);
            return doc.RootElement.ValueKind != JsonValueKind.Array
                ? []
                : doc.RootElement.EnumerateArray()
                    .Where(c => c.ValueKind == JsonValueKind.Object)
                    .Select(c => new BgCombatResult(Int(c, "turn"), Str(c, "result"), Str(c, "opponent"), Int(c, "taken"), Int(c, "dealt")))
                    .Where(c => c.Turn > 0 && c.Result.Length > 0)
                    .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>The saved prediction of each combat of <see cref="Combats"/> (same order, null where none was saved).</summary>
    public static IReadOnlyList<BgCombatPrediction?> Predictions(GameRecord game)
    {
        if (string.IsNullOrEmpty(game.CombatOdds))
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(game.CombatOdds);
            return doc.RootElement.ValueKind != JsonValueKind.Array
                ? []
                : doc.RootElement.EnumerateArray()
                    .Select(c => c.ValueKind != JsonValueKind.Object
                        ? null
                        : new BgCombatPrediction(Int(c, "turn"), Dbl(c, "win") ?? 0, Dbl(c, "tie") ?? 0, Dbl(c, "loss") ?? 0,
                            Range(c, "taken"), Range(c, "dealt")))
                    .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>Simulator accuracy over the saved combats that have a prediction (<see cref="BgSimAccuracy"/>).</summary>
    public static BgSimAccuracy SimAccuracy(IEnumerable<GameRecord> games)
    {
        int fights = 0, resultHits = 0, damageFights = 0, damageHits = 0;
        foreach (var game in games)
        {
            var predictions = Predictions(game);
            if (predictions.Count == 0)
            {
                continue;
            }

            var combats = Combats(game);
            for (var i = 0; i < Math.Min(combats.Count, predictions.Count); i++)
            {
                if (predictions[i] is not { } predicted || predicted.Turn != combats[i].Turn || combats[i].Result is not ("Win" or "Loss" or "Tie"))
                {
                    continue;
                }

                var actual = combats[i];
                fights++;
                resultHits += predicted.Likely == actual.Result ? 1 : 0;
                var (range, damage) = actual.Result switch
                {
                    "Win" => (predicted.Dealt, actual.DamageDealt),
                    "Loss" => (predicted.Taken, actual.DamageTaken),
                    _ => (null, 0),
                };

                // Damage nobody saw (a tie, or a result read from the boards with no health change) says nothing.
                if (damage > 0)
                {
                    damageFights++;
                    damageHits += range?.Covers(damage) == true ? 1 : 0;
                }
            }
        }

        return new BgSimAccuracy(fights, resultHits, damageFights, damageHits);
    }

    private static BgDamageRange? Range(JsonElement e, string name) =>
        e.TryGetProperty(name, out var r) && r.ValueKind == JsonValueKind.Object
            ? new BgDamageRange(Dbl(r, "mean") ?? 0, Int(r, "low"), Int(r, "high"), Int(r, "max"))
            : null;

    private static double? Dbl(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetDouble(out var d) ? d : null;

    /// <summary>Community numbers for a hero from the API (or stats pool) meta; solo only (no source publishes Duos heroes).</summary>
    public static BgHeroGlobal? GlobalOf(MetaHero? hero) =>
        hero is null || hero.AveragePosition <= 0
            ? null
            : new BgHeroGlobal(hero.AveragePosition, hero.PlacementShares, hero.CombatWinRate, hero.PickRate > 0 ? hero.PickRate : null);

    /// <summary>Results per hero. <paramref name="global"/> looks up community numbers by base hero id (null = none).</summary>
    public static IReadOnlyList<BgHeroStats> Heroes(
        IReadOnlyList<GameRecord> games,
        Func<string, string> baseHero,
        bool duos,
        Func<string, BgHeroGlobal?>? global = null)
    {
        // Pick rate: of the games that saved their hero offer, how often the hero was offered and how often picked.
        var offered = new Dictionary<string, int>(StringComparer.Ordinal);
        var pickedWhenOffered = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var game in games.Where(g => !string.IsNullOrEmpty(g.OfferedHeroes)))
        {
            var played = baseHero(game.HeroCardId);
            foreach (var hero in game.OfferedHeroes!.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(baseHero).Distinct(StringComparer.Ordinal))
            {
                offered[hero] = offered.GetValueOrDefault(hero) + 1;
                if (hero == played)
                {
                    pickedWhenOffered[hero] = pickedWhenOffered.GetValueOrDefault(hero) + 1;
                }
            }
        }

        var places = duos ? 4 : 8;
        return games
            .Where(g => g.Placement > 0)
            .GroupBy(g => baseHero(g.HeroCardId))
            .Select(group =>
            {
                var list = group.ToList();
                var counts = new int[places];
                foreach (var game in list.Where(g => g.Placement <= places))
                {
                    counts[game.Placement - 1]++;
                }

                var deltas = list.Select(g => g.RatingDelta).OfType<int>().ToList();
                var fights = CombatWinRates(list);
                var timesOffered = offered.GetValueOrDefault(group.Key);
                return new BgHeroStats(
                    group.Key,
                    list.Count,
                    deltas.Count > 0 ? deltas.Sum() : null,
                    list.Average(g => g.Placement),
                    counts,
                    fights,
                    timesOffered > 0 ? pickedWhenOffered.GetValueOrDefault(group.Key) / (double)timesOffered : null,
                    timesOffered,
                    duos ? null : global?.Invoke(group.Key));
            })
            .ToList();
    }

    // The hero chart needs only the turn and result. Avoid materializing every opponent, damage and combat record.
    private static Dictionary<int, double> CombatWinRates(List<GameRecord> games)
    {
        var counts = new Dictionary<int, (int Wins, int Total)>();
        foreach (var game in games)
        {
            if (string.IsNullOrEmpty(game.CombatResults)) continue;
            try
            {
                using var doc = JsonDocument.Parse(game.CombatResults);
                if (doc.RootElement.ValueKind != JsonValueKind.Array) continue;

                foreach (var combat in doc.RootElement.EnumerateArray())
                {
                    if (combat.ValueKind != JsonValueKind.Object) continue;
                    var turn = Int(combat, "turn");
                    if (turn <= 0 || !combat.TryGetProperty("result", out var result) || result.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    var won = result.ValueEquals("Win"u8);
                    if (!won && !result.ValueEquals("Tie"u8) && !result.ValueEquals("Loss"u8)) continue;
                    var (wins, total) = counts.GetValueOrDefault(turn);
                    counts[turn] = (wins + (won ? 1 : 0), total + 1);
                }
            }
            catch (JsonException)
            {
                // A broken recording contributes no combats, as in Combats.
            }
        }

        return counts.OrderBy(pair => pair.Key).ToDictionary(pair => pair.Key, pair => pair.Value.Wins / (double)pair.Value.Total);
    }

    /// <summary>Heroes with at least <paramref name="minGames"/> games in the chosen order (best first).</summary>
    public static IReadOnlyList<BgHeroStats> Sort(IEnumerable<BgHeroStats> heroes, BgHeroSort sort, int minGames = 1)
    {
        var shown = heroes.Where(h => h.Games >= minGames);
        return (sort switch
        {
            BgHeroSort.AveragePlacement => shown.OrderBy(h => h.AveragePlacement).ThenByDescending(h => h.Games),
            BgHeroSort.NetRating => shown.OrderByDescending(h => h.NetRating ?? int.MinValue).ThenByDescending(h => h.Games),
            BgHeroSort.PickRate => shown.OrderByDescending(h => h.PickRate ?? -1).ThenByDescending(h => h.Games),
            _ => shown.OrderByDescending(h => h.Games).ThenBy(h => h.AveragePlacement),
        }).ToList();
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    private static int Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i) ? i : 0;

    private static FaceMarks Marks(JsonElement m) =>
        m.TryGetProperty("marks", out var arr) && arr.ValueKind == JsonValueKind.Array
            ? MinionFaces.MarksOf(arr.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!))
            : FaceMarks.None;
}
