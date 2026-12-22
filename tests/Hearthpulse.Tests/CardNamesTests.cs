using System.Net;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.Tests;

/// <summary>The card names of another language for the card browser's search: read, cached, never a broken answer.</summary>
public sealed class CardNamesTests
{
    private const string List = """
        [{"id":"CS2_029","name":"Fireball","mechanics":["X"],"cost":4,"nested":{"id":"no","name":"no"}},
         {"name":"No id"},{"id":"EMPTY","name":""},5,
         {"id":"EX1_001","name":"Lightwarden"}]
        """;

    [Fact]
    public void The_list_gives_the_id_and_name_of_every_card_that_has_both()
    {
        var names = CardNames.ParseCards(Encoding.UTF8.GetBytes(List));

        Assert.Equal(2, names.Count);
        Assert.Equal("Fireball", names["CS2_029"]);
        Assert.Equal("Lightwarden", names["EX1_001"]);
        Assert.ThrowsAny<JsonException>(() => CardNames.ParseCards("<html>sign in</html>"u8));
    }

    [Fact]
    public async Task Names_are_kept_and_a_broken_answer_never_replaces_them()
    {
        var path = Path.Combine(AppPaths.Cache, "card-names.qaQA.json.gz");
        File.Delete(path);
        var calls = new List<string>();

        var fresh = await CardNames.LoadAsync("qaQA", new HttpClient(new Answer(HttpStatusCode.OK, List, calls)));
        var cached = await CardNames.LoadAsync("qaQA", new HttpClient(new Answer(HttpStatusCode.OK, "[]", calls)));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-3));
        var stale = await CardNames.LoadAsync("qaQA", new HttpClient(new Answer(HttpStatusCode.OK, "<html>sign in</html>", calls)));

        Assert.Equal("Fireball", fresh["CS2_029"]);
        Assert.Equal("Fireball", cached["CS2_029"]);
        Assert.Equal("Lightwarden", stale["EX1_001"]);
        // The fresh file is read without asking again; the stale one asks once and keeps its names.
        Assert.Equal(["https://api.hearthstonejson.com/v1/latest/qaQA/cards.collectible.json", "https://api.hearthstonejson.com/v1/latest/qaQA/cards.collectible.json"], calls);
    }

    [Fact]
    public async Task No_answer_and_no_file_give_no_names()
    {
        File.Delete(Path.Combine(AppPaths.Cache, "card-names.qbQB.json.gz"));

        var names = await CardNames.LoadAsync("qbQB", new HttpClient(new Answer(HttpStatusCode.ServiceUnavailable, "{}", [])));

        Assert.Empty(names);
    }

    [Fact]
    public async Task A_locale_that_is_not_one_is_never_asked_for()
    {
        var calls = new List<string>();

        var names = await CardNames.LoadAsync("../x", new HttpClient(new Answer(HttpStatusCode.OK, List, calls)));

        Assert.Empty(names);
        Assert.Empty(calls);
    }

    private sealed class Answer(HttpStatusCode status, string body, List<string> calls) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            calls.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
