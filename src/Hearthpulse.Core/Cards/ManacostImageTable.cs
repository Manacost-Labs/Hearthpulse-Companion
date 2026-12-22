using System.Text;

namespace Hearthpulse.Core.Cards;

/// <summary>
/// The Manacost image addresses of every card, packed for as long as the app runs: as strings the 14,000 cards' 56,000
/// addresses held 13 MB, though they share a dozen folders and mostly repeat the card's id. An address is kept as its
/// folder's number and its file name in UTF-8, with the id left out of both, and put together again when asked for.
/// </summary>
internal sealed class ManacostImageTable
{
    /// <summary>Stands for the card's id inside a kept folder or file name; an address that has it is kept whole.</summary>
    private const char IdMark = '\u0001';

    private const int None = 0;
    private const int Whole = 1;
    private const int FirstFolder = 2;

    private readonly Dictionary<string, int> _offsets;
    private readonly List<string> _folders = [];
    private readonly byte[] _packed;

    public ManacostImageTable(IReadOnlyDictionary<string, ManacostCardImages.Media> cards)
    {
        _offsets = new Dictionary<string, int>(cards.Count, StringComparer.Ordinal);
        var folders = new Dictionary<string, int>(StringComparer.Ordinal);
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8);
        foreach (var (id, media) in cards)
        {
            _offsets[id] = (int)stream.Position;
            Write(media.Horizontal);
            Write(media.Crop);
            Write(media.Art);
            Write(media.Render256);
            Write(media.Render512);

            void Write(string? url)
            {
                if (url is null)
                {
                    writer.Write7BitEncodedInt(None);
                    return;
                }

                if (id.Length == 0 || url.Contains(IdMark, StringComparison.Ordinal))
                {
                    writer.Write7BitEncodedInt(Whole);
                    writer.Write(url);
                    return;
                }

                var query = url.IndexOf('?', StringComparison.Ordinal);
                var file = url.AsSpan(0, query < 0 ? url.Length : query).LastIndexOf('/') + 1;
                var mark = IdMark.ToString();
                var folder = url[..file].Replace(id, mark, StringComparison.Ordinal);
                if (!folders.TryGetValue(folder, out var number))
                {
                    folders[folder] = number = _folders.Count;
                    _folders.Add(folder);
                }

                writer.Write7BitEncodedInt(FirstFolder + number);
                writer.Write(url[file..].Replace(id, mark, StringComparison.Ordinal));
            }
        }

        writer.Flush();
        _packed = stream.ToArray();
    }

    /// <summary>The card's addresses, or null for a card the catalogue does not have.</summary>
    public ManacostCardImages.Media? Get(string id)
    {
        if (!_offsets.TryGetValue(id, out var offset))
        {
            return null;
        }

        using var reader = new BinaryReader(new MemoryStream(_packed, offset, _packed.Length - offset, writable: false), Encoding.UTF8);
        return new ManacostCardImages.Media(Read(), Read(), Read(), Read(), Read());

        string? Read()
        {
            var kind = reader.Read7BitEncodedInt();
            return kind switch
            {
                None => null,
                Whole => reader.ReadString(),
                _ => (_folders[kind - FirstFolder] + reader.ReadString()).Replace(IdMark.ToString(), id, StringComparison.Ordinal),
            };
        }
    }
}
