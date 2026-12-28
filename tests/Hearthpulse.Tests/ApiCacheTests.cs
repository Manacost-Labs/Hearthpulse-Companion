using System.Net;
using System.Text.Json;
using Hearthpulse.Core;
using Hearthpulse.Core.Api;

namespace Hearthpulse.Tests;

/// <summary>
/// A 404 used to overwrite a good cached answer with "nothing" for six hours. A real answer from the last two days now
/// stands in; an older one, or none, is replaced by the remembered "nothing" as before.
/// </summary>
public sealed class ApiCacheTests
{
    private const string Answer = """{"data":[{"id":"TB_BaconShop_HERO_01","avg_placement":4.1}]}""";

    private const string CacheFile = "bg-heroes-top_50_percent.json";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Packed_answers_preserve_non_ascii_data_and_the_right_fetch_time(bool hasMeta)
    {
        const string data = """[{"id":"TB_BaconShop_HERO_01","avg_placement":4.1,"name":"Маг \"льда\""}]""";
        var meta = hasMeta ? ""","meta":{"fetched_at":"current","period":"неделя"}""" : "";
        var response = $$$"""{"data":{{{data}}},"fetched_at":"dataset"{{{meta}}},"ignored":true}""";
        var server = new Answers(response.Replace("Маг", new string('М', 4096), StringComparison.Ordinal));
        var folder = TestDataFolder.Scratch("api");
        var api = Data(server, folder);

        Assert.Single((await api.LoadHeroesAsync()).Heroes);
        Assert.Single((await api.LoadHeroesAsync()).Heroes);
        Assert.Equal(1, server.Requests);
        using var cache = JsonDocument.Parse(PackedCache.ReadAllBytes(Path.Combine(folder, CacheFile)));
        var root = cache.RootElement;
        Assert.Equal(new string('М', 4096) + " \"льда\"", root.GetProperty("data")[0].GetProperty("name").GetString());
        var savedMeta = root.GetProperty("meta");
        Assert.Equal(hasMeta ? "current" : "dataset", savedMeta.GetProperty("fetched_at").GetString());
        Assert.Equal(hasMeta, savedMeta.TryGetProperty("period", out var period));
        if (hasMeta)
        {
            Assert.Equal("неделя", period.GetString());
        }

        Assert.False(root.TryGetProperty("ignored", out _));
    }

    [Fact]
    public async Task A_404_keeps_a_good_answer_from_the_last_two_days()
    {
        var (folder, file) = CacheWith(Answer, TimeSpan.FromHours(8));
        var server = new NotFound();

        await new HearthpulseData(new HearthpulseApi(new HttpClient(server), "https://api.test/"), folder).LoadHeroesAsync();

        Assert.Equal(1, server.Requests);
        Assert.Equal(Answer, File.ReadAllText(file));
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
    }

    [Theory]
    [InlineData(Answer, 72)]
    [InlineData("""{"data":null}""", 8)]
    public async Task A_404_is_remembered_as_nothing_over_an_old_answer_or_no_answer(string cached, int ageHours)
    {
        var (folder, file) = CacheWith(cached, TimeSpan.FromHours(ageHours));
        var server = new NotFound();

        await new HearthpulseData(new HearthpulseApi(new HttpClient(server), "https://api.test/"), folder).LoadHeroesAsync();

        Assert.Equal(1, server.Requests);
        Assert.Equal("""{"data":null}""", File.ReadAllText(file));
        Assert.True(File.GetLastWriteTimeUtc(file) > DateTime.UtcNow - TimeSpan.FromMinutes(5));
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
    }

    [Fact]
    public async Task A_fresh_cache_file_that_cannot_be_read_is_asked_for_again()
    {
        // Zeros after a power cut: the file is young, so the API was not asked and the data stayed empty for six hours.
        var (folder, file) = CacheWith("\0\0\0\0", TimeSpan.FromMinutes(10));
        var server = new Answers();

        await new HearthpulseData(new HearthpulseApi(new HttpClient(server), "https://api.test/"), folder).LoadHeroesAsync();

        Assert.Equal(1, server.Requests);
        Assert.Contains("TB_BaconShop_HERO_01", File.ReadAllText(file), StringComparison.Ordinal);
    }

    /// <summary>
    /// A load that moves its answer into place still holds the file for a moment after its name appears. On Windows a load
    /// beside it was refused, answered "nothing", and the mulligan guide stayed away for five minutes.
    /// </summary>
    [Fact]
    public async Task A_cached_answer_is_read_while_another_load_still_holds_its_file()
    {
        var (folder, file) = CacheWith(Answer, TimeSpan.FromMinutes(10));
        var server = new Answers();
        await using var held = Hold(file);

        var slice = await Data(server, folder).LoadHeroesAsync();

        Assert.Equal("TB_BaconShop_HERO_01", Assert.Single(slice.Heroes).Key);
        Assert.Equal(0, server.Requests);
    }

    [Fact]
    public async Task A_404_keeps_a_good_answer_whose_file_another_load_still_holds()
    {
        var (folder, file) = CacheWith(Answer, TimeSpan.FromHours(8));
        BgHeroSlice slice;
        await using (Hold(file))
        {
            slice = await Data(new NotFound(), folder).LoadHeroesAsync();
        }

        Assert.Single(slice.Heroes);
        Assert.Equal(Answer, await File.ReadAllTextAsync(file));
    }

    [Fact]
    public async Task An_answer_that_cannot_be_cached_is_still_returned()
    {
        // A folder where the file goes: the move fails on every system, its retries included.
        var folder = TestDataFolder.Scratch("api");
        Directory.CreateDirectory(Path.Combine(folder, CacheFile));

        var slice = await Data(new Answers(), folder).LoadHeroesAsync();

        Assert.Single(slice.Heroes);
        Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(8)]
    public async Task Loads_side_by_side_all_get_the_answer(int? oldCopyHours)
    {
        for (var round = 0; round < 3; round++)
        {
            var folder = oldCopyHours is { } hours ? CacheWith(Answer, TimeSpan.FromHours(hours)).Folder : TestDataFolder.Scratch("api");
            var data = Data(new Answers(), folder);

            var slices = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => data.LoadHeroesAsync())));

            Assert.All(slices, s => Assert.Single(s.Heroes));
            Assert.Empty(Directory.GetFiles(folder, "*.tmp"));
            Assert.Single((await Data(new NotFound(), folder).LoadHeroesAsync()).Heroes);
        }
    }

    private static HearthpulseData Data(HttpMessageHandler server, string folder) =>
        new(new HearthpulseApi(new HttpClient(server), "https://api.test/"), folder);

    /// <summary>A handle like the move's: whoever opens the file without sharing writes and deletes is refused (Windows).</summary>
    private static FileStream Hold(string file) => new(file, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);

    private sealed class Answers(string body = Answer) : HttpMessageHandler
    {
        private int _requests;

        public int Requests => _requests;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }

    private static (string Folder, string File) CacheWith(string text, TimeSpan age)
    {
        var folder = Path.Combine(TestDataFolder.Path, "api-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var file = Path.Combine(folder, CacheFile);
        File.WriteAllText(file, text);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow - age);
        return (folder, file);
    }

    private sealed class NotFound : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"detail":"Not Found"}""") });
        }
    }
}
