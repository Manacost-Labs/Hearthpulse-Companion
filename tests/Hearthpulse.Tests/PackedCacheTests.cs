using System.Text;
using System.Text.Json;
using Hearthpulse.Core;

namespace Hearthpulse.Tests;

public sealed class PackedCacheTests : IDisposable
{
    private readonly string _folder = TestDataFolder.Scratch("hp-packed");
    private static readonly byte[] Answer = Encoding.UTF8.GetBytes("{\"data\":[" + string.Join(',', Enumerable.Range(0, 5000).Select(i => $"{{\"card\":\"CARD_{i}\"}}")) + "]}");

    private string File1 => Path.Combine(_folder, "answer.json");

    public void Dispose() => TestDataFolder.TryDelete(_folder);

    [Fact]
    public async Task An_answer_is_packed_on_disk_and_read_back_whole()
    {
        await PackedCache.WriteAsync(File1, Answer, CancellationToken.None);
        Assert.InRange(new FileInfo(File1).Length, 1, Answer.Length / 4);
        Assert.Equal(Answer, PackedCache.ReadAllBytes(File1));
        using var stream = PackedCache.Open(File1);
        using var doc = await JsonDocument.ParseAsync(stream);
        Assert.Equal(5000, doc.RootElement.GetProperty("data").GetArrayLength());
        Assert.Single(Directory.GetFiles(_folder)); // no temporary file left
    }

    [Fact]
    public async Task A_plain_file_of_an_earlier_version_is_read_and_a_small_one_stays_plain()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllBytes(File1, Answer);
        Assert.Equal(Answer, PackedCache.ReadAllBytes(File1));
        await PackedCache.WriteAsync(File1, "{\"data\":null}"u8.ToArray(), CancellationToken.None);
        Assert.Equal("{\"data\":null}", File.ReadAllText(File1));
        File.WriteAllBytes(File1, []);
        Assert.Empty(PackedCache.ReadAllBytes(File1));
    }

    [Fact]
    public async Task The_same_answer_only_renews_the_file()
    {
        await PackedCache.WriteAsync(File1, Answer, CancellationToken.None);
        var created = DateTime.UtcNow.AddDays(-9);
        File.SetCreationTimeUtc(File1, created);
        File.SetLastWriteTimeUtc(File1, created);
        // A reader that does not share writing: the file is not opened for writing at all.
        using (new FileStream(File1, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            await PackedCache.WriteAsync(File1, Answer, CancellationToken.None);
        }

        Assert.True(DateTime.UtcNow - File.GetLastWriteTimeUtc(File1) < TimeSpan.FromMinutes(5));
        if (OperatingSystem.IsWindows()) // elsewhere a file's creation time cannot be set
        {
            Assert.Equal(created, File.GetCreationTimeUtc(File1), TimeSpan.FromSeconds(1)); // still the first file, not a new one
        }

        await PackedCache.WriteAsync(File1, Answer.AsMemory(0, Answer.Length - 1), CancellationToken.None);
        Assert.Equal(Answer.Length - 1, PackedCache.ReadAllBytes(File1).Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_damaged_packed_file_is_unreadable_json_like_a_damaged_plain_one(bool cut)
    {
        await PackedCache.WriteAsync(File1, Answer, CancellationToken.None);
        var bytes = File.ReadAllBytes(File1);
        File.WriteAllBytes(File1, cut ? bytes[..(bytes.Length / 2)] : [.. bytes[..100], .. new byte[bytes.Length - 100]]);
        await Assert.ThrowsAnyAsync<JsonException>(async () =>
        {
            await using var stream = PackedCache.Open(File1);
            using var doc = await JsonDocument.ParseAsync(stream);
        });
        Assert.ThrowsAny<JsonException>(() =>
        {
            using var doc = JsonDocument.Parse(PackedCache.ReadAllBytes(File1));
        });
    }

    [Fact]
    public async Task A_plain_card_list_gives_way_to_its_packed_copy()
    {
        Directory.CreateDirectory(_folder);
        Assert.Equal(File1 + ".gz", PackedCache.Named(File1)); // nothing yet: where the first one goes
        File.WriteAllBytes(File1, Answer);
        Assert.Equal(File1, PackedCache.Named(File1));
        Assert.Equal(File1 + ".gz", await PackedCache.ReplaceAsync(File1, Answer, CancellationToken.None));
        Assert.Equal(File1 + ".gz", PackedCache.Named(File1));
        Assert.False(File.Exists(File1));
    }
}
