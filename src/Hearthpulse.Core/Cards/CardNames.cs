using System.Text.Json;

namespace Hearthpulse.Core.Cards;

/// <summary>
/// The names of the collectible cards in a language other than the card data's, so the Collection page's card browser
/// finds a card by its Russian or English name whichever language the interface speaks. Read from HearthstoneJSON's
/// collectible cards of that locale and kept in the cache folder as id → name, refreshed after two days like the card data.
/// </summary>
public static class CardNames
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(2);

    /// <summary>
    /// The names of a locale's collectible cards by card id ("enUS", "ruRU"); empty when they cannot be had. Never throws,
    /// except <see cref="OperationCanceledException"/> once <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    public static Task<IReadOnlyDictionary<string, string>> LoadAsync(string locale, HttpClient http, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(http);
        return Task.Run(() => LoadCoreAsync(locale, http, cancellationToken), CancellationToken.None);
    }

    private static async Task<IReadOnlyDictionary<string, string>> LoadCoreAsync(string locale, HttpClient http, CancellationToken cancellationToken)
    {
        if (locale.Length != 4 || !locale.All(char.IsAsciiLetter))
        {
            return new Dictionary<string, string>();
        }

        var path = Path.Combine(AppPaths.Cache, $"card-names.{locale}.json");
        var file = new FileInfo(path);
        if (!file.Exists || DateTime.UtcNow - file.LastWriteTimeUtc > MaxAge)
        {
            try
            {
                var bytes = await http.GetByteArrayAsync($"https://api.hearthstonejson.com/v1/latest/{locale}/cards.collectible.json", cancellationToken)
                    .ConfigureAwait(false);
                // Only a card list replaces the file: an error page or a cut-off body would leave the search without names for two days.
                var names = ParseCards(bytes);
                if (names.Count > 0)
                {
                    await File.WriteAllBytesAsync(path + ".tmp", Write(names), cancellationToken).ConfigureAwait(false);
                    File.Move(path + ".tmp", path, overwrite: true);
                    return names;
                }
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException or JsonException
                || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                Diag.Info($"Card names {locale}: not refreshed ({ex.Message})");
            }
        }

        try
        {
            return File.Exists(path) ? Read(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false)) : new Dictionary<string, string>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Diag.Info($"Card names {locale}: cache unreadable ({ex.Message})");
            return new Dictionary<string, string>();
        }
    }

    /// <summary>The id and name of every card of a HearthstoneJSON card list; other fields are skipped.</summary>
    internal static Dictionary<string, string> ParseCards(ReadOnlySpan<byte> json)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var reader = new Utf8JsonReader(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("The card list is not an array.");
        }

        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
            {
                reader.Skip();
                continue;
            }

            string? id = null, name = null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                var isId = reader.ValueTextEquals("id"u8);
                var isName = !isId && reader.ValueTextEquals("name"u8);
                reader.Read();
                if (reader.TokenType == JsonTokenType.String && (isId || isName))
                {
                    if (isId)
                    {
                        id = reader.GetString();
                    }
                    else
                    {
                        name = reader.GetString();
                    }
                }
                else
                {
                    reader.Skip();
                }
            }

            if (id is { Length: > 0 } && name is { Length: > 0 })
            {
                names[id] = name;
            }
        }

        return names;
    }

    private static byte[] Write(Dictionary<string, string> names)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var (id, name) in names)
            {
                writer.WriteString(id, name);
            }

            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    private static Dictionary<string, string> Read(ReadOnlySpan<byte> json)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var reader = new Utf8JsonReader(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException("The card names are not an object.");
        }

        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var id = reader.GetString();
            reader.Read();
            if (id is { Length: > 0 } && reader.TokenType == JsonTokenType.String && reader.GetString() is { Length: > 0 } name)
            {
                names[id] = name;
            }
            else
            {
                reader.Skip();
            }
        }

        return names;
    }
}
