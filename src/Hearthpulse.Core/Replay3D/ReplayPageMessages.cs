using System.Text.Json;

namespace Hearthpulse.Core.Replay3D;

/// <summary>Why the player stopped on an error card (<c>hp-replay-error</c>'s <c>code</c>).</summary>
public enum ReplayPageError
{
    /// <summary><c>pack-missing</c>: current.json or the manifest could not be fetched.</summary>
    PackMissing,

    /// <summary><c>pack-broken</c>: a pack file is not what it should be.</summary>
    PackBroken,

    /// <summary><c>pack-version</c>: the pack is of another schema than the player's.</summary>
    PackVersion,

    /// <summary><c>replay-unsupported</c>: the player does not read this file.</summary>
    ReplayUnsupported,

    /// <summary><c>webgl</c>: no WebGL, or its context was lost.</summary>
    WebGl,

    /// <summary><c>other</c>, or a code this app does not know.</summary>
    Other,
}

/// <summary>What an entry of the board's turn list is (<c>hp-replay-ready</c>'s <c>kind</c>).</summary>
public enum ReplayTurnKind
{
    /// <summary>The hero choice and the mulligan.</summary>
    Start,

    Turn,

    End,
}

/// <summary>A Battlegrounds combat's outcome; <see cref="None"/> for Constructed and a combat cut off.</summary>
public enum ReplayFightResult
{
    None,
    Win,
    Loss,
    Tie,
}

/// <summary>One entry of the board's turn list: its steps (from 0, both ends in), and in Battlegrounds its combat's result.</summary>
/// <param name="Side"><c>friendly</c> or <c>opposing</c> for a Constructed turn; null in Battlegrounds and for the start and end.</param>
public sealed record ReplayBoardTurn(int Turn, int FirstStep, int LastStep, ReplayTurnKind Kind, string? Side, ReplayFightResult Result)
{
    public int? CombatStep { get; init; }
}

/// <summary>A message the player's page sends the app (<c>docs/replay-3d.md</c>, "What the page tells").</summary>
public abstract record ReplayPageMessage;

/// <summary><c>hp-replay-step</c>: the step on the board now and its game turn.</summary>
public sealed record ReplayStepMessage(int Step, int Turn) : ReplayPageMessage;

/// <summary><c>hp-replay-progress</c>: parts of the load done out of <see cref="Total"/> (the player's five).</summary>
public sealed record ReplayProgressMessage(int Loaded, int Total) : ReplayPageMessage;

/// <summary><c>hp-replay-ready</c>: the board is up, with its number of steps and its turns, before the first step.</summary>
public sealed record ReplayReadyMessage(bool Battlegrounds, int Steps, IReadOnlyList<ReplayBoardTurn> Turns) : ReplayPageMessage;

/// <summary><c>hp-replay-card</c>: the card the pointer rests on (its zone and side), or none (<see cref="CardId"/> null).</summary>
public sealed record ReplayCardMessage(string? CardId, string? Zone, string? Side) : ReplayPageMessage;

/// <summary><c>hp-replay-error</c>: the player stopped on an error card; <see cref="Detail"/> is for the log only.</summary>
public sealed record ReplayErrorMessage(ReplayPageError Code, string Detail) : ReplayPageMessage;

/// <summary>
/// Reads the page's messages (<c>docs/replay-3d.md</c>, "What the page tells"; the player's <c>docs/player.md</c>, "What
/// the host hears"). WebView2 hands over the message as JSON, Avalonia's bridge as the JSON text, which may come as a
/// JSON string of it. Anything else, a message longer than its kind ever is, or a field out of reason is not the
/// player's: null. An older player sends only <c>hp-replay-step</c>; every other message is optional.
/// </summary>
public static class ReplayPageMessages
{
    // The player's steps and turns are a few hundred; past these a message is not the player's.
    public const int MaxStep = 1_000_000;
    public const int MaxTurn = 10_000;

    /// <summary>The longest message of any kind (a ready message of a long game); a step message is far shorter.</summary>
    public const int MaxLength = 256 * 1024;

    private const int MaxShort = 256;
    private const int MaxCard = 512;
    private const int MaxError = 4 * 1024;
    private const int MaxDetail = 300;
    private const int MaxTotal = 100;

    public static ReplayPageMessage? Read(string? json) => Read(json, nested: false);

    private static ReplayPageMessage? Read(string? json, bool nested)
    {
        if (string.IsNullOrEmpty(json) || json.Length > MaxLength)
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.String)
            {
                var inner = root.GetString();
                return !nested && inner is not null && inner.StartsWith('{') ? Read(inner, nested: true) : null;
            }

            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            return type.GetString() switch
            {
                "hp-replay-step" when json.Length <= MaxShort => StepOf(root),
                "hp-replay-progress" when json.Length <= MaxShort => ProgressOf(root),
                "hp-replay-card" when json.Length <= MaxCard => CardOf(root),
                "hp-replay-error" when json.Length <= MaxError => ErrorOf(root),
                "hp-replay-ready" => ReadyOf(root),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The code's name as the player sends it; anything unknown is <see cref="ReplayPageError.Other"/>.</summary>
    public static ReplayPageError ErrorCodeOf(string? code) => code switch
    {
        "pack-missing" => ReplayPageError.PackMissing,
        "pack-broken" => ReplayPageError.PackBroken,
        "pack-version" => ReplayPageError.PackVersion,
        "replay-unsupported" => ReplayPageError.ReplayUnsupported,
        "webgl" => ReplayPageError.WebGl,
        _ => ReplayPageError.Other,
    };

    private static ReplayStepMessage? StepOf(JsonElement root) =>
        IntOf(root, "step", 0, MaxStep, out var step) && IntOf(root, "turn", 0, MaxTurn, out var turn) ? new ReplayStepMessage(step, turn) : null;

    private static ReplayProgressMessage? ProgressOf(JsonElement root) =>
        IntOf(root, "total", 1, MaxTotal, out var total) && IntOf(root, "loaded", 0, total, out var loaded) ? new ReplayProgressMessage(loaded, total) : null;

    private static ReplayCardMessage? CardOf(JsonElement root)
    {
        if (!root.TryGetProperty("cardId", out var id) || id.ValueKind == JsonValueKind.Null)
        {
            return new ReplayCardMessage(null, null, null);
        }

        return id.ValueKind == JsonValueKind.String && id.GetString() is { } cardId && IsCardId(cardId)
            ? new ReplayCardMessage(cardId, WordOf(root, "zone"), WordOf(root, "side"))
            : null;
    }

    private static ReplayErrorMessage ErrorOf(JsonElement root)
    {
        var code = root.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.String ? c.GetString() : null;
        var detail = root.TryGetProperty("detail", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() ?? string.Empty : string.Empty;
        detail = new string(detail.Where(ch => !char.IsControl(ch)).Take(MaxDetail).ToArray());
        return new ReplayErrorMessage(ErrorCodeOf(code), detail);
    }

    /// <summary>
    /// The ready message: the steps, and the turns in order covering every step once (each entry's first step the one
    /// after the last entry's). A list that does not is not taken: the board is then read as an older player's.
    /// </summary>
    private static ReplayReadyMessage? ReadyOf(JsonElement root)
    {
        if (!IntOf(root, "steps", 1, MaxStep + 1, out var steps) || !root.TryGetProperty("turns", out var list) || list.ValueKind != JsonValueKind.Array
            || list.GetArrayLength() > MaxTurn * 2 + 2)
        {
            return null;
        }

        var battlegrounds = root.TryGetProperty("mode", out var mode) && mode.ValueKind == JsonValueKind.String && mode.GetString() == "battlegrounds";
        var turns = new List<ReplayBoardTurn>();
        var next = 0;
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object
                || !IntOf(item, "turn", 0, MaxTurn, out var turn)
                || !IntOf(item, "firstStep", 0, steps - 1, out var first) || first != next
                || !IntOf(item, "lastStep", first, steps - 1, out var last)
                || KindOf(WordOf(item, "kind")) is not { } kind)
            {
                return null;
            }

            turns.Add(new ReplayBoardTurn(turn, first, last, kind, WordOf(item, "side"), ResultOf(WordOf(item, "result")))
            {
                CombatStep = battlegrounds && kind == ReplayTurnKind.Turn && IntOf(item, "combatStep", first, last, out var combat) ? combat : null,
            });
            next = last + 1;
        }

        return turns.Count == 0 || next == steps ? new ReplayReadyMessage(battlegrounds, steps, turns) : null;
    }

    private static ReplayTurnKind? KindOf(string? kind) => kind switch
    {
        "start" => ReplayTurnKind.Start,
        "turn" => ReplayTurnKind.Turn,
        "end" => ReplayTurnKind.End,
        _ => null,
    };

    private static ReplayFightResult ResultOf(string? result) => result switch
    {
        "WIN" => ReplayFightResult.Win,
        "LOSS" => ReplayFightResult.Loss,
        "TIE" => ReplayFightResult.Tie,
        _ => ReplayFightResult.None,
    };

    /// <summary>A game card id: letters, digits and underscores, as the card data has them.</summary>
    internal static bool IsCardId(string id) => id.Length is > 0 and <= 64 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>A short plain word under <paramref name="name"/> (a zone, a side, a kind), else null.</summary>
    private static string? WordOf(JsonElement root, string name) =>
        root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.String
        && element.GetString() is { Length: > 0 and <= 32 } word && word.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? word
            : null;

    /// <summary>A whole number from <paramref name="min"/> to <paramref name="max"/>; a string or a fraction is not.</summary>
    private static bool IntOf(JsonElement root, string name, int min, int max, out int value)
    {
        value = 0;
        return root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.Number
            && element.TryGetInt32(out value) && value >= min && value <= max;
    }
}

/// <summary>
/// The board's steps against the table's (<c>docs/replay-3d.md</c>, "Steps"): an advertised combat start anchors
/// both halves of a Battlegrounds round. In Constructed the same number of steps maps one to
/// one; otherwise a step goes to the same moment of the same turn (the n-th turn of the board's list to the n-th turn of
/// the table's, the start to the start, the end to the last step). Without the board's turns (an older player) the
/// step is taken as it is.
/// </summary>
public static class ReplayBoardMap
{
    /// <summary>The table's step for the board's <paramref name="step"/>.</summary>
    /// <param name="table">The table's turns: first and last step, and whether it is the mulligan.</param>
    /// <param name="frames">The table's number of steps.</param>
    public static int ToTable(int step, ReplayReadyMessage? ready, IReadOnlyList<ReplayTableTurn> table, int frames)
    {
        if (ready is { Battlegrounds: true })
        {
            return MapRound(step, ready, table, frames, toBoard: false);
        }

        if (ready is null || ready.Steps == frames || ready.Turns.Count == 0 || table.Count == 0 || frames <= 0)
        {
            return step;
        }

        var last = frames - 1;
        var index = IndexOf(ready.Turns, t => step >= t.FirstStep && step <= t.LastStep);
        if (index < 0)
        {
            return last;
        }

        var at = ready.Turns[index];
        switch (at.Kind)
        {
            case ReplayTurnKind.End:
                return last;
            case ReplayTurnKind.Start:
                return table[0].Mulligan ? Lerp(step, at.FirstStep, at.LastStep, table[0].First, table[0].Last) : 0;
        }

        var nth = CountBefore(ready.Turns, index, t => t.Kind == ReplayTurnKind.Turn);
        var turns = table.Where(t => !t.Mulligan).ToList();
        return nth < turns.Count ? Math.Clamp(Lerp(step, at.FirstStep, at.LastStep, turns[nth].First, turns[nth].Last), 0, last) : last;
    }

    /// <summary>The board's step for the table's <paramref name="frame"/>.</summary>
    public static int ToBoard(int frame, ReplayReadyMessage? ready, IReadOnlyList<ReplayTableTurn> table, int frames)
    {
        if (ready is { Battlegrounds: true })
        {
            return MapRound(frame, ready, table, frames, toBoard: true);
        }

        if (ready is null || ready.Steps == frames || ready.Turns.Count == 0 || table.Count == 0)
        {
            return frame;
        }

        var last = ready.Steps - 1;
        var index = IndexOf(table, t => frame >= t.First && frame <= t.Last);
        if (index < 0)
        {
            return frame < table[0].First ? 0 : last;
        }

        var at = table[index];
        if (at.Mulligan)
        {
            return ready.Turns[0] is { Kind: ReplayTurnKind.Start } start ? Lerp(frame, at.First, at.Last, start.FirstStep, start.LastStep) : 0;
        }

        var nth = CountBefore(table, index, t => !t.Mulligan);
        var turns = ready.Turns.Where(t => t.Kind == ReplayTurnKind.Turn).ToList();
        return nth < turns.Count ? Math.Clamp(Lerp(frame, at.First, at.Last, turns[nth].FirstStep, turns[nth].LastStep), 0, last) : last;
    }

    // A transfer or a collapsed action may change the tavern and the combat independently.
    private static int MapRound(int step, ReplayReadyMessage ready, IReadOnlyList<ReplayTableTurn> table, int frames, bool toBoard)
    {
        var turns = ready.Turns;
        if (turns.Count == 0 || table.Count == 0 || frames <= 0)
        {
            return step;
        }

        if (toBoard)
        {
            if (step > table[^1].Last && turns[^1].Kind == ReplayTurnKind.End)
            {
                return turns[^1].LastStep;
            }

            var row = table.FirstOrDefault(t => step >= t.First && step <= t.Last);
            if (row.Combat is { } start && turns.FirstOrDefault(t => t.Turn == row.Number && t.CombatStep.HasValue) is { CombatStep: { } fight } board)
            {
                return MapPhase(step, row.First, start, row.Last, board.FirstStep, fight, board.LastStep);
            }
        }
        else
        {
            var board = turns.FirstOrDefault(t => step >= t.FirstStep && step <= t.LastStep);
            if (board?.Kind == ReplayTurnKind.End)
            {
                return frames - 1;
            }

            if (board?.CombatStep is { } fight && table.FirstOrDefault(t => t.Number == board.Turn) is { Combat: { } start } row)
            {
                return MapPhase(step, board.FirstStep, fight, board.LastStep, row.First, start, row.Last);
            }
        }

        return Math.Clamp(step, 0, (toBoard ? ready.Steps : frames) - 1);
    }

    private static int MapPhase(int step, int from, int combat, int to, int first, int fight, int last) =>
        step < combat ? Lerp(step, from, combat - 1, first, Math.Max(first, fight - 1)) : Lerp(step, combat, to, fight, last);

    /// <summary>The same share of the way through one span in the other.</summary>
    private static int Lerp(int value, int from, int to, int first, int last) =>
        to <= from ? first : first + (int)Math.Round((value - from) * (double)(last - first) / (to - from));

    private static int IndexOf<T>(IReadOnlyList<T> list, Func<T, bool> match)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (match(list[i]))
            {
                return i;
            }
        }

        return -1;
    }

    private static int CountBefore<T>(IReadOnlyList<T> list, int index, Func<T, bool> counts)
    {
        var n = 0;
        for (var i = 0; i < index; i++)
        {
            if (counts(list[i]))
            {
                n++;
            }
        }

        return n;
    }
}

/// <summary>A turn of the table of steps: its first and last step, and whether it is the mulligan.</summary>
public readonly record struct ReplayTableTurn(int First, int Last, bool Mulligan, int Number = 0, int? Combat = null);
