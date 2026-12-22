using System.Globalization;
using System.Text;
using Logix.Power;

namespace Hearthpulse.Core.Replay;

public sealed partial class ReplayRecorder
{
    private void AfterMove(Entity entity)
    {
        // A card played from hand is announced once it has left the hand (face up, or as a secret's card back).
        if (entity.Zone == "HAND")
        {
            return;
        }

        foreach (var block in _blocks)
        {
            if (block is { Type: "PLAY", Emitted: false } && block.Source?.Id == entity.Id)
            {
                EmitPlay(block);
            }
            else if (block.Trigger is { } keyword && block.Source?.Id == entity.Id && _shown.TryGetValue(entity.Id, out var shown) && !shown.Hidden)
            {
                // An opponent's secret, revealed by its own trigger.
                block.Trigger = null;
                Emit($"t {shown.Id} {keyword}");
            }
        }
    }

    private void EmitEntity(GameState game, Entity entity, Shown shown, string? origin)
    {
        var line = new StringBuilder(64);
        line.Append(CultureInfo.InvariantCulture, $"E {shown.Id} {shown.Side} {shown.Zone} {shown.Position} {shown.Card} ");
        line.Append(shown.Hidden ? "-" : Token(entity.CardType));
        shown.Attacks = false;
        if (!shown.Hidden)
        {
            foreach (var (tag, value) in entity.Tags.Select(t => (Tag: TagNames.GetValueOrDefault(t.Key, t.Key), t.Value)).OrderBy(t => t.Tag, StringComparer.Ordinal))
            {
                if (!Zero(value) && Writes(entity, shown, tag))
                {
                    line.Append(' ').Append(tag).Append('=').Append(Token(value));
                    shown.Attacks |= tag == AttacksThisTurn;
                }
            }
        }
        else if (origin is not null)
        {
            line.Append(" ORIGIN=").Append(origin);
        }

        Emit(line.ToString());
        NoteCorpseCard(game, entity, shown);
    }

    /// <summary>
    /// A tag a face-up card's lines carry: <see cref="CardTags"/> always, <see cref="SleepTags"/> for a minion in play,
    /// <see cref="SecretTags"/> for a card in a secret zone (a quest, a questline, a secret), <see cref="Exhausted"/> for a
    /// secret there, <see cref="ScriptTags"/> for a card in hand, <see cref="LocationCooldown"/> for a location in play.
    /// </summary>
    private static bool Writes(Entity entity, Shown shown, string tag) =>
        CardTags.Contains(tag)
        || (SleepTags.Contains(tag) && shown.Zone == "PLAY" && entity.CardType == "MINION")
        || (SecretTags.Contains(tag) && shown.Zone == "SECRET")
        || (tag == Exhausted && shown.Zone == "SECRET" && entity.Has(GameTag.Secret))
        || (ScriptTags.Contains(tag) && shown.Zone == "HAND")
        || (tag == LocationCooldown && shown.Zone == "PLAY" && entity.CardType == "LOCATION");

    /// <summary>
    /// Whether a change of a sleep tag can change whether the minion sleeps. NUM_TURNS_IN_PLAY counts every turn start:
    /// only leaving 0 and coming back to 0 (a minion that re-enters play) matter. NUM_ATTACKS_THIS_TURN matters only on
    /// the minion's first turn, and its clearing once a written count is on the card.
    /// </summary>
    private static bool SleepWorth(Entity entity, Shown shown, string tag, string previous, string value)
    {
        switch (tag)
        {
            case TurnsInPlay:
                return Zero(previous) != Zero(value);
            case AttacksThisTurn:
                if (Zero(value) ? !shown.Attacks : entity.GetInt(TurnsInPlay) != 0)
                {
                    return false;
                }

                shown.Attacks = !Zero(value);
                return true;
            default:
                return true;
        }
    }

    private static bool Zero(string value) => value.Length == 0 || value == "0";

    private void Remove(Shown? shown, int entityId)
    {
        if (shown is null)
        {
            return;
        }

        _shown.Remove(entityId);
        _corpseCards[0].Remove(entityId);
        _corpseCards[1].Remove(entityId);
        _left[entityId] = (shown.Zone, shown.Side);
        Emit(string.Create(CultureInfo.InvariantCulture, $"X {shown.Id}"));
    }

    /// <summary>
    /// Writes a play (<c>P</c>) or a use (<c>U</c>) with its target. The log sets CARD_TARGET inside the block, before a
    /// played card leaves the hand. A card from hand takes the target set in this block only (one it kept from an earlier
    /// play is stale); a hero power or location used on the same target again keeps its tag unchanged.
    /// </summary>
    private void EmitPlay(Pending block)
    {
        if (block.Source is not { } source || !_shown.TryGetValue(source.Id, out var shown))
        {
            return;
        }

        block.Emitted = true;
        var target = source.GetInt(CardTarget);
        Emit($"{(block.Used ? 'U' : 'P')} {shown.Id} {FaceUpId(block.Used || target != block.TargetBefore ? target : 0)}");
    }

    /// <summary>Writes the open uses not written yet (of <paramref name="sourceId"/> only, when given).</summary>
    private void EmitUses(int sourceId = 0)
    {
        foreach (var block in _blocks)
        {
            if (block is { Used: true, Emitted: false } && (sourceId == 0 || block.Source?.Id == sourceId))
            {
                EmitPlay(block);
            }
        }
    }

    private void EmitAttack(Pending block, int defender)
    {
        if (block.Source is not { } source || !_shown.TryGetValue(source.Id, out var attacker))
        {
            return;
        }

        block.Emitted = true;
        Emit($"A {attacker.Id} {FaceUpId(defender)}");
    }

    /// <summary>The replay id of a face-up card, else "-".</summary>
    private string FaceUpId(int entityId) =>
        entityId > 0 && _shown.TryGetValue(entityId, out var shown) && !shown.Hidden
            ? shown.Id.ToString(CultureInfo.InvariantCulture)
            : "-";

    private string FaceUpCard(Entity? entity) =>
        entity is not null && _shown.TryGetValue(entity.Id, out var shown) && !shown.Hidden && shown.Card != "-" ? shown.Card : "-";

    private void Emit(string line)
    {
        WriteRope(step: line[0] is 'B' or 'A' or 'C' or 'c');
        Add(line);
    }

    private void Add(string line)
    {
        if (_events.Count >= MaxEvents)
        {
            Truncated = true;
            return;
        }

        _events.Add(line);
    }

    /// <summary>A value as one space-free token.</summary>
    private static string Token(string value) => value.Length == 0 ? "-" : value.Replace(' ', '_');

    private sealed class Shown(int id)
    {
        public int Id { get; } = id;

        public string Zone { get; set; } = string.Empty;

        public char Side { get; set; }

        public int Position { get; set; }

        public string Card { get; set; } = "-";

        public bool Hidden { get; set; }

        /// <summary>The card's lines last wrote a NUM_ATTACKS_THIS_TURN above 0.</summary>
        public bool Attacks { get; set; }
    }

    private sealed class Pending(string type, Entity? source, int targetBefore, bool used)
    {
        public string Type { get; } = type;

        public Entity? Source { get; } = source;

        /// <summary>The source's CARD_TARGET when the block started.</summary>
        public int TargetBefore { get; } = targetBefore;

        /// <summary>A PLAY block of a card already on the table: a hero power or a location used (<c>U</c>).</summary>
        public bool Used { get; } = used;

        public bool Emitted { get; set; }

        /// <summary>The keyword of an opponent's secret's trigger, until the block reveals the secret.</summary>
        public string? Trigger { get; set; }
    }
}
