using System.Globalization;
using Hearthpulse.Core.Cards;
using Logix.Power;

namespace Hearthpulse.Core.Replay;

/// <summary>
/// What the client draws beside the cards (<c>docs/match-replay.md</c>, "What the client draws"): the Death Knight
/// corpse counters, which card a trigger belongs to, the rope at the end of a turn.
/// </summary>
public sealed partial class ReplayRecorder
{
    /// <summary>
    /// The rope burns in the last 20 seconds of a turn: <c>m_RopeCapSeconds</c> of the client's TurnTimer prefab
    /// (37.2.2). The app's own turn timer warns at <see cref="Tracking.TurnClockView.RopeSeconds"/>, later than that.
    /// </summary>
    internal const int RopeSeconds = 20;

    private const string Corpses = "CORPSES";
    private const string CorpsesSpent = "CORPSES_SPENT_THIS_GAME";
    private const string CorpseSpender = "CORPSE_SPENDER";
    private const string Timeout = "TIMEOUT";
    private const string KeywordField = "TriggerKeyword=";

    /// <summary>
    /// The TriggerKeyword of a TRIGGER block for which the client plays an effect on the card that triggered
    /// (<c>TriggerSpellController.GetActorTriggerSpellType</c>), by name and by number, and the two it shows another way:
    /// a deathrattle's skull and a secret. The rest (mostly no keyword at all) shows nothing on the card.
    /// </summary>
    private static readonly Dictionary<string, string> TriggerKeywords = Keywords(
        ("TRIGGER_VISUAL", 32), ("END_OF_TURN_TRIGGER", 3744), ("OVERHEAL", 2821), ("DEATHRATTLE", 217), ("SECRET", 219),
        ("POISONOUS", 363), ("NON_KEYWORD_POISONOUS", 1944), ("VENOMOUS", 2853), ("LIFESTEAL", 685),
        ("LIFESTEAL_DAMAGES_OPPOSING_HERO", 1675), ("INSPIRE", 403), ("OVERKILL", 923), ("SPELLBURST", 1427),
        ("NON_KEYWORD_SPELLBURST", 2672), ("COUNTER", 340), ("FRENZY", 1637), ("HONORABLE_KILL", 1920), ("AVENGE", 2129),
        ("LOCK_VISUAL", 4414));

    private static readonly Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> TriggerKeywordOf =
        TriggerKeywords.GetAlternateLookup<ReadOnlySpan<char>>();

    private readonly Func<DateTime?>? _lineTime;

    // Face-up Death Knight cards that bring up a side's corpse counter (local, opponent), by game entity id, and the
    // counter last written: -1 while it is not shown.
    private readonly HashSet<int>[] _corpseCards = [new(), new()];
    private readonly int[] _corpses = [-1, -1];

    // The running turn: whose it is, when it began (null between turns), its limit and the seconds last written.
    private int _turnPlayer;
    private DateTime? _turnStart;
    private int _turnLimit;
    private int _ropeWritten = -1;

    /// <param name="lineTime">
    /// The time of the log line being handled (<see cref="PowerParser.LastTimestamp"/>), as for the turn clock; without
    /// it the rope is not recorded.
    /// </param>
    public ReplayRecorder(Func<DateTime?>? lineTime = null) => _lineTime = lineTime;

    /// <summary>The card data that tells a Death Knight card; without it only the Death Knight hero is known.</summary>
    public CardDb Cards { get; set; } = CardDb.Empty;

    /// <summary>
    /// The log line about to be parsed. The parser does not pass on a block's TriggerKeyword, so it is read here, and only
    /// when a TRIGGER block starts.
    /// </summary>
    public string? Line { private get; set; }

    private static Dictionary<string, string> Keywords(params (string Name, int Number)[] keywords)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, number) in keywords)
        {
            map[name] = name;
            map[number.ToString(CultureInfo.InvariantCulture)] = name;
        }

        return map;
    }

    private void ResetClient()
    {
        for (var side = 0; side < 2; side++)
        {
            _corpseCards[side].Clear();
            _corpses[side] = -1;
        }

        StopTurn();
    }

    // ---- Corpses ---------------------------------------------------------------------------------------------------

    /// <summary>
    /// The client's rule (<c>CorpseCounter.ShouldShowCorpseCounter</c>): a side shows its counter while a card of only the
    /// Death Knight class, or one with CORPSE_SPENDER, is its hero, hero power, weapon, on its board, among its open
    /// secrets or, on our side, in hand. CORPSES itself is no sign: the log gives it for both players of every class.
    /// </summary>
    private void NoteCorpseCard(GameState game, Entity entity, Shown shown)
    {
        var counts = !shown.Hidden && (shown.Zone is "PLAY" or "SECRET" || (shown.Zone == "HAND" && shown.Side == 'L')) && SpendsCorpses(entity);
        for (var side = 0; side < 2; side++)
        {
            if (counts && side == SideIndex(shown.Side))
            {
                _corpseCards[side].Add(entity.Id);
                WriteCorpses(game, side);
            }
            else
            {
                _corpseCards[side].Remove(entity.Id);
            }
        }
    }

    private static int SideIndex(char side) => side == 'L' ? 0 : 1;

    private bool SpendsCorpses(Entity entity) =>
        entity.GetInt(CorpseSpender) == 1
        || (Cards.Get(entity.CardId) is { } card
            ? card.CardClass == "DEATHKNIGHT" && card.Classes.Count <= 1
            : entity.CardType == "HERO" && entity.CardId.StartsWith("HERO_11", StringComparison.Ordinal));

    /// <summary>The corpses a player can spend, while the counter is up.</summary>
    private void WriteCorpses(GameState game, int side)
    {
        if (_corpseCards[side].Count == 0)
        {
            return;
        }

        var player = game.Players.Values.FirstOrDefault(p => (p.PlayerId == game.LocalPlayerId) == (side == 0));
        var entity = player is null ? null : game.Entities.GetValueOrDefault(player.EntityId);
        var corpses = entity is null ? 0 : Math.Max(0, entity.GetInt(Corpses) - entity.GetInt(CorpsesSpent));
        if (corpses != _corpses[side])
        {
            _corpses[side] = corpses;
            Emit(string.Create(CultureInfo.InvariantCulture, $"V {(side == 0 ? 'L' : 'O')} {Corpses} {corpses}"));
        }
    }

    /// <summary>
    /// Takes down a counter whose last Death Knight card is gone. Only between blocks: inside one a card changes zones,
    /// or a hero is replaced, in several lines.
    /// </summary>
    private void HideCorpses()
    {
        for (var side = 0; side < 2; side++)
        {
            if (_corpses[side] >= 0 && _corpseCards[side].Count == 0)
            {
                _corpses[side] = -1;
                Emit($"V {(side == 0 ? 'L' : 'O')} {Corpses} -1");
            }
        }
    }

    // ---- Triggers --------------------------------------------------------------------------------------------------

    /// <summary>
    /// Writes which card a TRIGGER block belongs to (<c>t</c>), where the block starts: what it does follows. An
    /// enchantment's trigger shows on the card it is attached to. A card the player does not see is not written; an
    /// opponent's secret waits until the block reveals it (<see cref="AfterMove"/>).
    /// </summary>
    private void NoteTrigger(GameState game, Pending block)
    {
        if (block.Source is not { } source || Keyword(Line) is not { } keyword)
        {
            return;
        }

        var host = source.CardType == "ENCHANTMENT" ? game.Entities.GetValueOrDefault(source.GetInt("ATTACHED")) : source;
        if (host is null || !_shown.TryGetValue(host.Id, out var shown))
        {
            return;
        }

        if (!shown.Hidden)
        {
            Emit($"t {shown.Id} {keyword}");
        }
        else if (shown.Zone == "SECRET" && host == source)
        {
            block.Trigger = keyword;
        }
    }

    private static string? Keyword(string? line)
    {
        var at = line?.LastIndexOf(KeywordField, StringComparison.Ordinal) ?? -1;
        return at >= 0 && TriggerKeywordOf.TryGetValue(line.AsSpan(at + KeywordField.Length).Trim(), out var keyword) ? keyword : null;
    }

    // ---- Rope ------------------------------------------------------------------------------------------------------

    /// <summary>A turn's clock starts at MAIN_READY (as in <see cref="Tracking.TurnClock"/>); no TIMEOUT tag, no rope.</summary>
    private void StartTurn(GameState game)
    {
        StopTurn();
        var player = game.Players.Values.FirstOrDefault(p => game.Entities.GetValueOrDefault(p.EntityId)?.GetInt("CURRENT_PLAYER") == 1);
        var limit = player is null ? 0 : game.Entities.GetValueOrDefault(player.EntityId)?.GetInt(Timeout) ?? 0;
        if (player is not null && limit > 0 && _lineTime?.Invoke() is { } now)
        {
            (_turnPlayer, _turnStart, _turnLimit) = (player.PlayerId, now, limit);
        }
    }

    private void StopTurn()
    {
        _turnStart = null;
        _ropeWritten = -1;
    }

    /// <summary>
    /// A longer TIMEOUT of the player whose turn runs is that turn's limit from now on: an away player's 10 seconds end
    /// at the first move, and with them the rope. A shorter one is for that player's next turn.
    /// </summary>
    private void ExtendTurn(PlayerSlot player, string value)
    {
        if (_turnStart is null || player.PlayerId != _turnPlayer
            || !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) || limit <= _turnLimit)
        {
            return;
        }

        _turnLimit = limit;
        if (_ropeWritten >= 0)
        {
            var elapsed = Elapsed();
            AddRope(elapsed);
            if (elapsed < limit - RopeSeconds)
            {
                _ropeWritten = -1;
            }
        }
    }

    private int Elapsed() =>
        _turnStart is { } start && _lineTime?.Invoke() is { } now ? (int)Math.Clamp((now - start).TotalSeconds, 0, 86_400) : 0;

    /// <summary>
    /// The rope (<c>r elapsed limit</c>): a line for the second it lit, ahead of the first event after it, then one with
    /// the time of every step (<paramref name="step"/>) taken while it burns.
    /// </summary>
    private void WriteRope(bool step)
    {
        if (_turnStart is null)
        {
            return;
        }

        var elapsed = Elapsed();
        var lit = Math.Max(0, _turnLimit - RopeSeconds);
        if (elapsed < lit)
        {
            return;
        }

        if (_ropeWritten < 0)
        {
            AddRope(lit);
        }

        if (step && elapsed != _ropeWritten)
        {
            AddRope(elapsed);
        }
    }

    private void AddRope(int elapsed)
    {
        _ropeWritten = elapsed;
        Add(string.Create(CultureInfo.InvariantCulture, $"r {elapsed} {_turnLimit}"));
    }
}
