using System.Globalization;
using System.Text.Json;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Media = Hearthpulse.Core.Cards.ManacostCardImages.Media;

namespace Hearthpulse.Tests;

/// <summary>The packed image catalogue gives back every address exactly as the catalogue had it.</summary>
public sealed class ManacostImageTableTests
{
    [Fact]
    public void Every_address_comes_back_as_it_was()
    {
        var cards = new Dictionary<string, Media>(StringComparer.Ordinal)
        {
            ["BG21_025"] = new("https://api.kolodahearthstone.com/uploads/horizontal-art/r8/battleground_card/BG21_025.webp?v=2026-10-21%2009%3A15%3A08",
                null, "https://api.kolodahearthstone.com/uploads/art/BG21_025.jpg", "https://api.hs-manacost.ru/v1/renders/BG21_025/normal_256.webp?v=f95421a94344",
                "https://api.hs-manacost.ru/v1/renders/BG21_025/normal_512.webp?v=f95421a94344"),
            // The id of another card inside the folder, a slash in the query, letters outside ASCII, nothing after the folder.
            ["1"] = new("https://api.hs-manacost.ru/v1/renders/BG21_025/1.webp?from=a/1", "https://api.hs-manacost.ru/v1/карта/", string.Empty, "1", "?v=1"),
            // The mark that stands for the id is already in the address.
            ["CS2_029"] = new("https://api.hs-manacost.ru/\u0001/CS2_029.webp", null, null, null, "\u0001"),
            [string.Empty] = new(null, "https://api.hs-manacost.ru/none.webp", null, null, null),
            ["EMPTY"] = new(null, null, null, null, null),
        };

        var table = new ManacostImageTable(cards);

        foreach (var (id, media) in cards)
        {
            Assert.Equal(media, table.Get(id));
        }

        Assert.Null(table.Get("bg21_025"));
        Assert.Null(table.Get("BG21_02"));
    }

    /// <summary>The catalogue is packed on disk too; the plain file an earlier version left is read as it is.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_saved_catalogue_is_read_packed_or_plain(bool packed)
    {
        var folder = Directory.CreateTempSubdirectory("hp-catalogue-").FullName;
        try
        {
            var file = Path.Combine(folder, "manacost-images.json");
            var cards = Enumerable.Range(0, 200).Select(i => i.ToString("'CARD_'000", CultureInfo.InvariantCulture)).ToDictionary(
                id => id, id => new Media(null, $"https://api.hs-manacost.ru/crop/{id}.webp?v=1", null, $"https://api.hs-manacost.ru/v1/renders/{id}/normal_256.webp", null), StringComparer.Ordinal);
            var json = JsonSerializer.SerializeToUtf8Bytes(cards);
            if (packed)
            {
                await PackedCache.WriteAsync(file, json, CancellationToken.None);
                Assert.True(new FileInfo(file).Length < json.Length / 4);
            }
            else
            {
                await File.WriteAllBytesAsync(file, json);
            }

            var table = await new ManacostCardImages(file).GetAsync(http: null);

            Assert.NotNull(table);
            Assert.All(cards, card => Assert.Equal(card.Value, table.Get(card.Key)));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
