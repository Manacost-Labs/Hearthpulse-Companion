using System.Net;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Api;
using Microsoft.Extensions.Time.Testing;

namespace Hearthpulse.Tests;

/// <summary>
/// The Hearthpulse API client: error envelopes parse into codes, and the community stats parse from the shapes the API
/// serves. Accounts (sign-in through hearthpulse.net) are covered by <see cref="AccountTests"/>.
/// </summary>
public sealed class HearthpulseApiTests
{
    [Theory]
    [InlineData(401, """{"detail":{"code":"INVALID_TOKEN","message":"Missing or invalid API token"}}""", "INVALID_TOKEN")]
    [InlineData(404, """{"detail":"Not Found"}""", "NOT_AVAILABLE")]
    [InlineData(422, """{"detail":[{"loc":["body","email"],"msg":"field required"}]}""", "VALIDATION_ERROR")]
    [InlineData(503, "<html>down</html>", "SERVER_ERROR")]
    public void Errors_parse_from_every_envelope(int status, string body, string code)
    {
        var result = HearthpulseApi.Parse(status, Encoding.UTF8.GetBytes(body));

        Assert.False(result.Ok);
        Assert.Equal(code, result.Error!.Code);
    }

    [Fact]
    public void Success_unwraps_data()
    {
        var result = HearthpulseApi.Parse(200, """{"data":[1,2],"meta":{}}"""u8);

        Assert.True(result.Ok);
        Assert.Equal(2, result.Data.GetArrayLength());
    }

    [Fact]
    public void Heroes_parse_from_the_battlegrounds_endpoint()
    {
        using var doc = JsonDocument.Parse("""
            [{"hero":"Lord Jaraxxus","dbfId":59807,"pick_rate":"55.07%","avg_placement":3.702,"tier":"S","id":"TB_BaconShop_HERO_37",
              "pick_rate_value":55.07,"placement_distribution":["22.00%","18.23%","13.63%","11.11%","9.30%","8.56%","8.80%","8.37%"]},
             {"hero":"Broken","id":"X","avg_placement":null}]
            """);

        var heroes = HearthpulseData.ParseHeroes(doc.RootElement);

        var hero = Assert.Single(heroes.Values);
        Assert.Equal(3.702, hero.AveragePosition, 3);
        Assert.Equal(0.5507, hero.PickRate, 4);
        Assert.Equal(0.6497, hero.Top4Rate, 4);
        Assert.Equal(0.22, hero.FirstRate, 4);
        Assert.Equal(0, hero.DataPoints);
    }

    [Fact]
    public void Minions_and_archetypes_parse()
    {
        using var minions = JsonDocument.Parse("""
            [{"card_id":"BG35_883","tavern_tier":6,"normal":{"impact":-0.4,"avg_placement_with":3.9,"games_with_minion":12034},"golden":{}}]
            """);
        using var archetypes = JsonDocument.Parse("""
            {"total":1,"archetypes":[{"archetype_id":56,"name":"Quest Priest","slug":"quest-priest","player_class":"PRIEST",
              "total_games":19342,"win_rate":53.59,"pct_of_total":11.04}]}
            """);

        var card = HearthpulseData.ParseMinions(minions.RootElement)["BG35_883"];
        var archetype = Assert.Single(HearthpulseData.ParseArchetypes(archetypes.RootElement));

        Assert.Equal(3.9, card.AveragePlacement);
        Assert.Equal(12034, card.DataPoints);
        Assert.Equal("PRIEST", archetype.Class);
        Assert.Equal(0.5359, archetype.WinRate, 4);
        Assert.Equal(10365, archetype.Wins);
        Assert.Equal(0.1104, archetype.Share, 4);
    }

    [Theory]
    [InlineData("legend", "LEGEND")]
    [InlineData("top-500-legend", "LEGEND")]
    [InlineData("diamond", "DIAMOND_THROUGH_LEGEND")]
    [InlineData("all", "ALL")]
    public void Ranks_map_to_hsreplay_ranges(string rank, string expected) =>
        Assert.Equal(expected, HearthpulseData.RankRange(rank));

    [Theory]
    [InlineData("utf-8", false, false)]
    [InlineData("utf-8", true, true)]
    [InlineData("utf-16", true, false)]
    [InlineData("utf-16", false, true)]
    public async Task The_buffered_answer_preserves_its_encoding_after_the_response_is_disposed(string charset, bool header, bool bom)
    {
        var encoding = Encoding.GetEncoding(charset);
        var bytes = encoding.GetBytes("""{"data":"Маг","meta":{"period":"день"}}""");
        using var http = new HttpClient(new Answer(_ =>
        {
            var content = new ByteArrayContent(bom ? [.. encoding.GetPreamble(), .. bytes] : bytes);
            content.Headers.ContentType = new("application/json") { CharSet = header ? charset : null };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        }));

        var result = await new HearthpulseApi(http, "https://api.test/").GetAsync("heroes");
        Assert.Equal("Маг", result.Data.GetString());
        Assert.Equal("день", result.Meta.GetProperty("period").GetString());
    }

    [Fact]
    public async Task Invalid_utf8_in_a_name_keeps_the_replacement_character()
    {
        using var http = new HttpClient(new Answer(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([.. "{\"data\":\""u8, 0xff, .. "\"}"u8]),
        }));
        var result = await new HearthpulseApi(http, "https://api.test/").GetAsync("heroes");
        Assert.Equal("\uFFFD", result.Data.GetString());
    }

    [Fact]
    public async Task An_answer_in_an_unknown_charset_is_a_failed_request_not_an_exception()
    {
        // A captive portal or a proxy answering with a charset .NET does not know: reading the text throws.
        var api = new HearthpulseApi(new HttpClient(new Portal()), "https://api.test/");

        var result = await api.GetAsync("api/v1/meta");

        Assert.False(result.Ok);
    }

    [Theory]
    [InlineData(429, "{}", "RATE_LIMITED")]
    [InlineData(405, "", "NOT_AVAILABLE")]
    [InlineData(418, """{"detail":{"message":"teapot"}}""", "HTTP_418")]
    [InlineData(200, "<html>portal</html>", "BAD_RESPONSE")]
    public void Other_statuses_and_a_page_instead_of_json_get_their_own_codes(int status, string body, string code)
    {
        var result = HearthpulseApi.Parse(status, Encoding.UTF8.GetBytes(body));

        Assert.False(result.Ok);
        Assert.Equal((status, code), (result.Error!.Status, result.Error.Code));
    }

    [Fact]
    public void A_success_keeps_its_meta_and_a_body_without_data_is_the_data()
    {
        var wrapped = HearthpulseApi.Parse(200, """{"data":[1,2],"meta":{"period":"past_week"}}"""u8);
        Assert.Equal(2, wrapped.Data.GetArrayLength());
        Assert.Equal("past_week", wrapped.Meta.GetProperty("period").GetString());

        var bare = HearthpulseApi.Parse(204, []);
        Assert.True(bare.Ok);
        Assert.Equal(JsonValueKind.Object, bare.Data.ValueKind);
        Assert.Equal(JsonValueKind.Undefined, bare.Meta.ValueKind);
    }

    [Fact]
    public async Task A_request_carries_the_token_and_asks_for_json_and_a_lost_network_is_offline()
    {
        var seen = new List<HttpRequestMessage>();
        var api = new HearthpulseApi(new HttpClient(new Answer(request =>
        {
            seen.Add(request);
            return request.RequestUri!.AbsolutePath.EndsWith("down", StringComparison.Ordinal)
                ? throw new HttpRequestException("no route")
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"data":1}""") };
        })), "https://api.test/v1");

        var ok = await api.GetAsync("me", bearer: "secret");
        var down = await api.GetAsync("down");

        Assert.Equal(1, ok.Data.GetInt32());
        Assert.Equal(new Uri("https://api.test/v1/me"), seen[0].RequestUri);
        Assert.Equal("Bearer secret", seen[0].Headers.Authorization!.ToString());
        Assert.Contains("application/json", seen[0].Headers.Accept.ToString(), StringComparison.Ordinal);
        Assert.Null(seen[1].Headers.Authorization);
        Assert.Equal(new ApiError(0, "OFFLINE", "no route"), down.Error);
    }

    [Fact]
    public async Task No_answer_in_20_seconds_is_offline_and_the_callers_own_cancel_goes_on_as_a_cancel()
    {
        var time = new FakeTimeProvider();
        var asked = new SemaphoreSlim(0);
        var api = new HearthpulseApi(new HttpClient(new Hang(asked)), "https://api.test/") { Time = time };

        var waiting = api.GetAsync("slow");
        Assert.True(await asked.WaitAsync(TimeSpan.FromMinutes(1)));
        time.Advance(HearthpulseApi.Timeout);
        var result = await waiting.WaitAsync(TimeSpan.FromMinutes(1));
        Assert.Equal("OFFLINE", result.Error!.Code);
        Assert.Contains("in time", result.Error.Message, StringComparison.Ordinal);

        using var cancel = new CancellationTokenSource();
        var cancelled = api.GetAsync("slow", cancellationToken: cancel.Token);
        Assert.True(await asked.WaitAsync(TimeSpan.FromMinutes(1)));
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled.WaitAsync(TimeSpan.FromMinutes(1)));
    }

    /// <summary>Answers each request with what the function gives (or throws).</summary>
    private sealed class Answer(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }

    /// <summary>Never answers: says it was asked, then waits until the request is cancelled.</summary>
    private sealed class Hang(SemaphoreSlim asked) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            asked.Release();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            throw new InvalidOperationException("not reached");
        }
    }

    private sealed class Portal : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var content = new ByteArrayContent("<html>log in</html>"u8.ToArray());
            content.Headers.TryAddWithoutValidation("Content-Type", "text/html; charset=no-such-charset");
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = content });
        }
    }
}
