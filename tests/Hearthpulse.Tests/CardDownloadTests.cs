using System.Net;
using System.Text;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Tests;

public sealed class CardDownloadTests
{
    private sealed class Feed(Func<Stream> body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(request.RequestUri!.Host == "api.hearthstonejson.com"
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body()) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private static string Cache(string locale) => Path.Combine(AppPaths.Cache, $"cards.{locale}.json");

    [Fact]
    public async Task A_card_spanning_chunks_is_cached_once_and_reopens_without_a_download()
    {
        var text = new string('я', 90_000);
        var bytes = Encoding.UTF8.GetBytes($$"""[{"id":"TEST_1","text":"{{text}}"},{"id":"TEST_2","name":"Two"}]""");
        var reads = 0;
        using var http = new HttpClient(new Feed(() =>
        {
            reads++;
            return new MemoryStream(bytes);
        }));
        var path = Cache("tsDL");
        File.Delete(path + ".gz");
        var cards = await CardDb.LoadAsync("tsDL", http);
        Assert.Equal(text, cards.Get("TEST_1")!.Text);
        Assert.Equal("Two", cards.NameOf("TEST_2"));
        Assert.Equal(bytes, PackedCache.ReadAllBytes(path + ".gz"));
        Assert.Equal(text, (await CardDb.LoadAsync("tsDL", http)).Get("TEST_1")!.Text);
        Assert.Equal(1, reads);
    }

    [Theory]
    [InlineData("tsDC", false)]
    [InlineData("tsDO", true)]
    public async Task A_truncated_or_oversize_response_keeps_the_old_cache(string locale, bool oversize)
    {
        var path = Cache(locale);
        var old = """[{"id":"OLD","name":"Old"}]"""u8.ToArray();
        await PackedCache.ReplaceAsync(path, old, CancellationToken.None);
        File.SetLastWriteTimeUtc(path + ".gz", DateTime.UtcNow.AddDays(-4));
        var payload = Encoding.UTF8.GetBytes("""[{"id":"NEW"}""" + new string(' ', 70_000) + (oversize ? "]" : ""));
        using var http = new HttpClient(new Feed(() => new MemoryStream(payload))) { MaxResponseContentBufferSize = oversize ? 65536 : 100000 };
        var cards = await CardDb.LoadAsync(locale, http);
        Assert.Equal("Old", cards.NameOf("OLD"));
        Assert.Equal(old, PackedCache.ReadAllBytes(path + ".gz"));
    }

    private sealed class WaitingBody(TaskCompletionSource started) : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }

    [Fact]
    public async Task Cancelling_after_the_headers_stops_a_stalled_body_without_publishing_a_cache()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var http = new HttpClient(new Feed(() => new WaitingBody(started)));
        using var stop = new CancellationTokenSource();
        var loading = CardDb.LoadAsync("tsDX", http, stop.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => loading.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.False(File.Exists(Cache("tsDX") + ".gz"));
    }
}
