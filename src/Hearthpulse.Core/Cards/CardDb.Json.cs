using System.Text.Json;

namespace Hearthpulse.Core.Cards;

public sealed partial class CardDb
{
    /// <summary>
    /// Reads the HearthstoneJSON card array in 64 KB chunks. A <see cref="JsonDocument"/> of the 12 MB file kept ~50 MB
    /// of buffers rented from the shared array pool alive after parsing, and a buffer of the whole file lands on the
    /// large object heap; the chunks stay below it. Values of an unexpected type read as empty, as before; a body that is
    /// not a JSON array throws <see cref="JsonException"/>.
    /// </summary>
    internal static List<Card> ParseList(Stream json)
    {
        var chunks = new CardChunks(json.CanSeek ? (int)Math.Min(json.Length / 350, 100_000) : 0);
        while (true)
        {
            var free = chunks.Free.Span;
            if (chunks.Advance(json.ReadAtLeast(free, free.Length, throwOnEndOfStream: false)))
            {
                return chunks.Cards;
            }
        }
    }

    // Both the cache and the HTTP body can return short reads. Fill a chunk before retrying its last card.
    private sealed class CardChunks(int capacity)
    {
        private readonly CardListReader _reader = new(capacity);
        private byte[] _buffer = new byte[64 * 1024];
        private int _held;

        public Memory<byte> Free => _buffer.AsMemory(_held);
        public List<Card> Cards => _reader.Cards;

        public bool Advance(int read)
        {
            _held += read;
            var final = _held < _buffer.Length;
            var consumed = _reader.Consume(_buffer.AsSpan(0, _held), final);
            if (!final)
            {
                _buffer.AsSpan(consumed, _held - consumed).CopyTo(_buffer);
                _held -= consumed;
                if (_held == _buffer.Length)
                {
                    // One card larger than the buffer.
                    Array.Resize(ref _buffer, _buffer.Length * 2);
                }
            }

            return final;
        }
    }

    /// <inheritdoc cref="ParseList(Stream)"/>
    internal static List<Card> ParseList(ReadOnlySpan<byte> json)
    {
        var list = new CardListReader(json.Length / 350);
        list.Consume(json, isFinalBlock: true);
        return list.Cards;
    }

    /// <summary>The card array fed in chunks: each card is read once it is complete in the chunk.</summary>
    private sealed class CardListReader(int capacity)
    {
        private readonly StringPool _strings = new();
        private JsonReaderState _state;
        private bool _bomChecked;
        private bool _started;
        private bool _ended;

        // About 350 bytes per card in HearthstoneJSON.
        public List<Card> Cards { get; } = new(capacity);

        /// <summary>Reads what is complete in <paramref name="data"/>; returns how many bytes it used.</summary>
        public int Consume(ReadOnlySpan<byte> data, bool isFinalBlock)
        {
            var offset = 0;
            if (!_bomChecked)
            {
                // A byte order mark is valid in a file, but not for Utf8JsonReader.
                _bomChecked = true;
                offset = data.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]) ? 3 : 0;
            }

            var reader = new Utf8JsonReader(data[offset..], isFinalBlock, _state);
            var checkpoint = reader;
            while (reader.Read())
            {
                if (!_started)
                {
                    if (reader.TokenType != JsonTokenType.StartArray)
                    {
                        throw new JsonException("The card data is not a JSON array.");
                    }

                    _started = true;
                }
                else if (reader.TokenType == JsonTokenType.EndArray && reader.CurrentDepth == 0)
                {
                    // Anything after the array other than white space makes a later Read throw.
                    _ended = true;
                }
                else if (reader.TokenType == JsonTokenType.StartObject)
                {
                    // A partial card leaves the checkpoint before its opening brace. The next chunk retries it.
                    if (!TryReadCard(ref reader, _strings, out var card))
                    {
                        break;
                    }

                    if (card is not null)
                    {
                        Cards.Add(card);
                    }
                }
                else if (!reader.TrySkip())
                {
                    break;
                }

                checkpoint = reader;
            }

            if (isFinalBlock && !_ended)
            {
                throw new JsonException("The card data ends before the card array does.");
            }

            _state = checkpoint.CurrentState;
            return offset + (int)checkpoint.BytesConsumed;
        }
    }

    private static bool TryReadCard(ref Utf8JsonReader reader, StringPool strings, out Card? card)
    {
        string id = string.Empty, name = string.Empty, text = string.Empty, type = string.Empty, rarity = string.Empty,
            cardClass = string.Empty, set = string.Empty, race = string.Empty;
        int dbfId = 0, cost = 0, attack = 0, health = 0, armor = 0, techLevel = 0, premiumDbfId = 0, normalDbfId = 0, skinParentId = 0, copyOf = 0;
        var referencesAutoAttack = false;
        bool howToEarn = false, collectible = false, poolMinion = false, poolSpell = false, hero = false, duosExclusive = false, timewarp = false;
        IReadOnlyList<string> races = Array.Empty<string>(), mechanics = Array.Empty<string>(), runes = Array.Empty<string>(),
            classes = Array.Empty<string>();

        // Every recognised key fits in 32 ASCII characters, even at six bytes per JSON escape.
        Span<char> key = stackalloc char[32 * 6];
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            ReadOnlySpan<char> field = reader.ValueSpan.Length <= key.Length ? key[..reader.CopyString(key)] : default;
            if (!reader.Read())
            {
                break;
            }

            switch (field)
            {
                case "id": id = ReadString(ref reader); break;
                case "dbfId": dbfId = ReadInt(ref reader); break;
                case "name": name = ReadString(ref reader); break;
                case "text": text = ReadString(ref reader); break;
                case "cost": cost = ReadInt(ref reader); break;
                case "attack": attack = ReadInt(ref reader); break;
                case "health": health = ReadInt(ref reader); break;
                case "armor": armor = ReadInt(ref reader); break;
                case "type": type = strings.Read(ref reader); break;
                case "rarity": rarity = strings.Read(ref reader); break;
                case "cardClass": cardClass = strings.Read(ref reader); break;
                case "classes": classes = ReadStrings(ref reader, strings); break;
                case "set": set = strings.Read(ref reader); break;
                case "race": race = strings.Read(ref reader); break;
                case "races": races = ReadStrings(ref reader, strings); break;
                case "referencedTags": referencesAutoAttack = ReferencesAutoAttack(ref reader); break;
                case "mechanics": mechanics = ReadStrings(ref reader, strings); break;
                case "runeCost": runes = ReadRunes(ref reader, strings); break;
                case "collectible": collectible = ReadBool(ref reader); break;
                case "techLevel": techLevel = ReadInt(ref reader); break;
                case "isBattlegroundsPoolMinion": poolMinion = ReadBool(ref reader); break;
                case "isBattlegroundsPoolSpell": poolSpell = ReadBool(ref reader); break;
                case "battlegroundsHero": hero = ReadBool(ref reader); break;
                case "isBattlegroundsDuosExclusive": duosExclusive = ReadBool(ref reader); break;
                case "battlegroundsTimewarpCard": timewarp = ReadFlag(ref reader); break;
                case "battlegroundsPremiumDbfId": premiumDbfId = ReadInt(ref reader); break;
                case "battlegroundsNormalDbfId": normalDbfId = ReadInt(ref reader); break;
                case "battlegroundsSkinParentId": skinParentId = ReadInt(ref reader); break;
                case "countAsCopyOfDbfId": copyOf = ReadInt(ref reader); break;
                case "howToEarn": howToEarn = ReadString(ref reader).Length > 0; break;
                default: SkipValue(ref reader); break;
            }
        }

        // An incomplete nested value (including an unknown field) can stop at an inner end token.
        card = null;
        if (reader.TokenType != JsonTokenType.EndObject || reader.CurrentDepth != 1)
        {
            return false;
        }

        if (id.Length == 0)
        {
            return true;
        }

        card = new Card
        {
            Id = id,
            DbfId = dbfId,
            Name = name,
            Text = text,
            Cost = cost,
            Attack = attack,
            Health = health,
            Armor = armor,
            Type = type,
            Rarity = rarity,
            CardClass = cardClass,
            Classes = classes,
            Set = set,
            Races = races.Count > 0 ? races : race.Length > 0 ? [race] : Array.Empty<string>(),
            ReferencesAutoAttack = referencesAutoAttack,
            Mechanics = mechanics,
            Runes = runes,
            Collectible = collectible,
            TechLevel = techLevel,
            IsBattlegroundsPoolMinion = poolMinion,
            IsBattlegroundsPoolSpell = poolSpell,
            IsBattlegroundsHero = hero,
            IsBattlegroundsDuosExclusive = duosExclusive,
            IsTimewarp = timewarp,
            BattlegroundsPremiumDbfId = premiumDbfId,
            BattlegroundsNormalDbfId = normalDbfId,
            BattlegroundsSkinParentId = skinParentId,
            CountAsCopyOfDbfId = copyOf,
            HasHowToEarn = howToEarn,
        };
        return true;
    }

    /// <summary>A string value, else empty (an object or array value is skipped).</summary>
    private static string ReadString(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString() ?? string.Empty;
        }

        SkipValue(ref reader);
        return string.Empty;
    }

    /// <summary>True only for a true value; any other value (an object or array is skipped) reads as false.</summary>
    private static bool ReadBool(ref Utf8JsonReader reader)
    {
        if (reader.TokenType is JsonTokenType.True or JsonTokenType.False)
        {
            return reader.TokenType == JsonTokenType.True;
        }

        SkipValue(ref reader);
        return false;
    }

    /// <summary>A flag HearthstoneJSON writes as a number (<c>"battlegroundsTimewarpCard":1</c>): true for non-zero or true.</summary>
    private static bool ReadFlag(ref Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.Number ? ReadInt(ref reader) != 0 : ReadBool(ref reader);

    private static int ReadInt(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.Number)
        {
            return reader.TryGetInt32(out var value) ? value : 0;
        }

        SkipValue(ref reader);
        return 0;
    }

    // Check the one relevant tag without allocating an array per card.
    private static bool ReferencesAutoAttack(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            SkipValue(ref reader);
            return false;
        }

        var found = false;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            found |= reader.TokenType == JsonTokenType.String && reader.ValueTextEquals("AUTO_ATTACK"u8);
            SkipValue(ref reader);
        }

        return found;
    }

    /// <summary>The strings of an array value (other items are ignored), else empty.</summary>
    private static IReadOnlyList<string> ReadStrings(ref Utf8JsonReader reader, StringPool strings)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            SkipValue(ref reader);
            return Array.Empty<string>();
        }

        // A single mechanic or race is the common case. Only allocate a list for a second entry.
        string? first = null;
        List<string>? list = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.String)
            {
                SkipValue(ref reader);
                continue;
            }

            var value = strings.Read(ref reader);
            if (first is null)
            {
                first = value;
            }
            else
            {
                (list ??= new List<string>(2) { first }).Add(value);
            }
        }

        return list is not null ? list.ToArray() : first is null ? Array.Empty<string>() : [first];
    }

    /// <summary>The rune types of <c>runeCost</c> with a count above 0, upper case; see <see cref="RunesOf"/>.</summary>
    private static IReadOnlyList<string> ReadRunes(ref Utf8JsonReader reader, StringPool strings)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
        {
            SkipValue(ref reader);
            return Array.Empty<string>();
        }

        List<string>? runes = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var rune = reader.GetString() ?? string.Empty;
            if (!reader.Read())
            {
                break;
            }

            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var count) && count > 0)
            {
                (runes ??= new List<string>(3)).Add(strings.Get(rune.ToUpperInvariant()));
            }
            else
            {
                SkipValue(ref reader);
            }
        }

        return runes is null ? Array.Empty<string>() : runes.ToArray();
    }

    private static void SkipValue(ref Utf8JsonReader reader)
    {
        if (!reader.TrySkip())
        {
            // TrySkip rewinds on a partial object. Drain its tokens so its fields cannot be read as card fields.
            while (reader.Read())
            {
            }
        }
    }

    /// <summary>
    /// One instance per distinct value: type, rarity, class, set, races, mechanics and runes repeat across tens of
    /// thousands of cards (5 MB of duplicate strings for ruRU).
    /// </summary>
    private sealed class StringPool
    {
        private readonly HashSet<string> _strings = new(StringComparer.Ordinal);

        public string Read(ref Utf8JsonReader reader)
        {
            // Card classes and mechanics are short. Look up their decoded text before allocating a string.
            if (reader.TokenType != JsonTokenType.String || reader.ValueSpan.Length > 64)
            {
                return Get(ReadString(ref reader));
            }

            Span<char> buffer = stackalloc char[64];
            var value = buffer[..reader.CopyString(buffer)];
            var lookup = _strings.GetAlternateLookup<ReadOnlySpan<char>>();
            return lookup.TryGetValue(value, out var known) ? known : Add(value.ToString());
        }

        public string Get(string value) => _strings.TryGetValue(value, out var known) ? known : Add(value);

        private string Add(string value)
        {
            _strings.Add(value);
            return value;
        }
    }
}
