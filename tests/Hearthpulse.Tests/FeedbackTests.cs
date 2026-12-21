using System.Net;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Diagnostics;

namespace Hearthpulse.Tests;

/// <summary>
/// Feedback to the site (docs/report-a-problem.md, "Feedback"): the request as the site's contract names it, its
/// limits, the log's tail without personal data, and every way a send can end.
/// </summary>
public sealed class FeedbackTests : IDisposable
{
    private const string Id = "3f2b8c1e-6d4a-4f0b-9a57-2c1d5e7f8a90";
    private static readonly DateTime At = new(2026, 12, 21, 18, 0, 0, DateTimeKind.Utc);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"hp-feedback-{Guid.NewGuid():N}");
    private readonly FakeSite _site = new();
    private readonly AccountActivity _journal = new(null);

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private FeedbackClient Client() => new(new HttpClient(_site), new Uri("https://site.test/api/v1/feedback"), _journal);

    private static FeedbackMessage Message(string text = "The deck panel shows 31 cards", string? contact = null, string? page = null, string? log = null) =>
        FeedbackMessage.Build(Id, FeedbackKind.Bug, text, contact, page, log, "wpf", "0.16.0", "ru", At);

    private string Log(IEnumerable<string> lines)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllLines(Path.Combine(_dir, DiagnosticsBundle.AppLogFile), lines);
        return _dir;
    }

    [Fact]
    public async Task A_message_goes_as_the_sites_contract_names_it()
    {
        var message = FeedbackMessage.Build(Id, FeedbackKind.Data, "  Винрейт колоды не тот  ", " discord: ivan ", "Decks", "INFO Started\nINFO Ready", "avalonia", "0.16.0", "ru", At);

        Assert.Equal(FeedbackOutcome.Sent, await Client().SendAsync(message));

        var request = Assert.Single(_site.Requests);
        Assert.Equal((HttpMethod.Post, "https://site.test/api/v1/feedback", "application/json"), (request.Method, request.Url, request.ContentType));
        // Feedback is never tied to an account: no sign-in goes with it.
        Assert.False(request.Authorized);
        using var doc = JsonDocument.Parse(request.Body);
        var root = doc.RootElement;
        Assert.Equal(
            ["v", "app", "id", "version", "ui", "os", "language", "kind", "message", "contact", "page", "diagnostics", "at"],
            root.EnumerateObject().Select(p => p.Name));
        Assert.Equal(1, root.GetProperty("v").GetInt32());
        Assert.Equal("hearthpulse", root.GetProperty("app").GetString());
        Assert.Equal(Id, root.GetProperty("id").GetString());
        Assert.Equal("0.16.0", root.GetProperty("version").GetString());
        Assert.Equal("avalonia", root.GetProperty("ui").GetString());
        Assert.InRange(root.GetProperty("os").GetString()!.Length, 1, 120);
        Assert.Equal("ru", root.GetProperty("language").GetString());
        Assert.Equal("data", root.GetProperty("kind").GetString());
        Assert.Equal("Винрейт колоды не тот", root.GetProperty("message").GetString());
        Assert.Equal("discord: ivan", root.GetProperty("contact").GetString());
        Assert.Equal("Decks", root.GetProperty("page").GetString());
        Assert.Equal("INFO Started\nINFO Ready", root.GetProperty("diagnostics").GetString());
        Assert.Equal("2026-12-21T18:00:00Z", root.GetProperty("at").GetString());
        // Russian text travels as itself: six-byte escapes would eat the body's limit.
        Assert.Contains("Винрейт", request.Body, StringComparison.Ordinal);
    }

    [Fact]
    public void Without_technical_data_the_page_and_the_log_are_null_and_so_is_an_empty_contact()
    {
        using var doc = JsonDocument.Parse(Message(contact: "   ").ToJson());

        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("contact").ValueKind);
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("page").ValueKind);
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("diagnostics").ValueKind);
    }

    [Theory]
    [InlineData(FeedbackKind.Bug, "bug")]
    [InlineData(FeedbackKind.Data, "data")]
    [InlineData(FeedbackKind.Idea, "idea")]
    public void A_kind_goes_by_the_sites_word(FeedbackKind kind, string expected) =>
        Assert.Equal(expected, FeedbackMessage.Build(Id, kind, "x", null, null, null, "wpf", "0.16.0", "en", At).Kind);

    [Fact]
    public void The_text_and_the_contact_are_cut_to_the_sites_limits()
    {
        // The 4000th character is the first half of an emoji: the pair goes whole, not split.
        var text = new string('я', FeedbackMessage.MaxMessage - 1) + "😀 and more";
        var message = Message(text, contact: new string('c', 300) + "\nsecond line");

        Assert.Equal(new string('я', FeedbackMessage.MaxMessage - 1), message.Message);
        Assert.Equal(new string('c', FeedbackMessage.MaxContact), message.Contact);
        Assert.Equal(new string('a', FeedbackMessage.MaxMessage), Message(new string('a', FeedbackMessage.MaxMessage)).Message);
        Assert.Equal("one\ntwo", Message("one\r\ntwo").Message);
        Assert.Equal("a b", Message(contact: "a\r\nb").Contact);
        Assert.Throws<ArgumentException>(() => Message("  \n "));
    }

    [Theory]
    [InlineData("Overview", "Overview")]
    [InlineData("My.Stats_2-a", "My.Stats_2-a")]
    [InlineData("", null)]
    [InlineData("Мои колоды", null)]
    [InlineData("two words", null)]
    [InlineData("ThisPageNameIsLongerThanTheFortyCharactersTheSiteTakes", null)]
    public void A_page_name_the_site_would_refuse_is_left_out(string page, string? expected) =>
        Assert.Equal(expected, Message(page: page).Page);

    [Fact]
    public void A_long_log_keeps_its_newest_whole_lines_within_the_sites_48_kb()
    {
        var lines = Enumerable.Range(1, 2000).Select(i => $"INFO line {i:0000} " + new string('x', 60)).ToArray();

        var diagnostics = Message(log: string.Join('\n', lines)).Diagnostics!;

        Assert.InRange(Encoding.UTF8.GetByteCount(diagnostics), 40_000, FeedbackMessage.MaxDiagnosticsBytes);
        Assert.EndsWith(lines[^1], diagnostics, StringComparison.Ordinal);
        Assert.StartsWith("INFO line ", diagnostics, StringComparison.Ordinal);
        Assert.DoesNotContain(lines[0], diagnostics, StringComparison.Ordinal);
    }

    [Fact]
    public void The_log_gives_way_so_the_whole_body_fits_64_kb()
    {
        // Quotes and backslashes double in JSON: a text of 4000 quotes, and a log of backslashes that fits the
        // diagnostics limit as text and is twice that in the body.
        var text = new string('"', FeedbackMessage.MaxMessage);
        var lines = Enumerable.Range(1, 1500).Select(i => $"INFO {i:0000} " + new string('\\', 60)).ToArray();

        var message = Message(text, contact: new string('\\', FeedbackMessage.MaxContact), page: "Overview", log: string.Join('\n', lines));

        Assert.InRange(Encoding.UTF8.GetByteCount(message.ToJson()), 1, FeedbackMessage.MaxBodyBytes);
        Assert.Equal(text, message.Message);
        // The body's limit, not the log's own, decided how much of the log went: its newest whole lines.
        Assert.InRange(Encoding.UTF8.GetByteCount(message.Diagnostics!), 1, FeedbackMessage.MaxDiagnosticsBytes - 1000);
        Assert.EndsWith(lines[^1], message.Diagnostics!, StringComparison.Ordinal);
        Assert.StartsWith("INFO ", message.Diagnostics!, StringComparison.Ordinal);
    }

    [Fact]
    public void A_log_of_one_endless_line_is_left_out_rather_than_cut_mid_line() =>
        Assert.Null(Message(log: new string('x', FeedbackMessage.MaxDiagnosticsBytes + 1)).Diagnostics);

    [Fact]
    public void The_logs_tail_is_its_last_200_lines_without_personal_data()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var user = Environment.UserName;
        var lines = Enumerable.Range(1, 300).Select(i => $"INFO line {i:000}").ToList();
        lines.Add($"INFO Player Innkeeper#2187 (innkeeper@example.com) opened {Path.Combine(profile, "AppData", "settings.json")}");
        lines.Add("INFO Authorization: Bearer abcdefgh12345678 https://site.test/cb?token=tok-secret-1");
        lines.Add($"INFO Signed in as {user} on this machine");

        var tail = FeedbackMessage.LogTail(Log(lines))!;

        Assert.Equal(FeedbackMessage.LogLines, tail.Split('\n').Length);
        Assert.StartsWith("INFO line 104", tail, StringComparison.Ordinal);
        Assert.DoesNotContain("Innkeeper#2187", tail, StringComparison.Ordinal);
        Assert.DoesNotContain("innkeeper@example.com", tail, StringComparison.Ordinal);
        Assert.DoesNotContain("abcdefgh12345678", tail, StringComparison.Ordinal);
        Assert.DoesNotContain("tok-secret-1", tail, StringComparison.Ordinal);
        Assert.Contains("INFO Player Player1#1001 (<email>) opened ", tail, StringComparison.Ordinal);
        Assert.Contains("Bearer <token>", tail, StringComparison.Ordinal);
        if (profile.Length >= 4)
        {
            Assert.DoesNotContain(profile, tail, StringComparison.OrdinalIgnoreCase);
        }

        if (user.Length >= 3)
        {
            Assert.EndsWith("INFO Signed in as <user> on this machine", tail, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_log_longer_than_the_read_starts_at_a_whole_line()
    {
        // 300 KB of lines: the read takes the last 256 KB, and the piece of a line it starts inside is dropped.
        var lines = Enumerable.Range(1, 150).Select(i => $"INFO {i:000} " + new string('y', 2000)).ToList();

        var tail = FeedbackMessage.LogTail(Log(lines))!;

        Assert.All(tail.Split('\n'), line => Assert.Matches(@"^INFO \d{3} y{2000}$", line));
        Assert.EndsWith(lines[^1], tail, StringComparison.Ordinal);
    }

    [Fact]
    public void No_log_means_no_tail()
    {
        Assert.Null(FeedbackMessage.LogTail(Path.Combine(_dir, "missing")));
        Assert.Null(FeedbackMessage.LogTail(Log([])));
    }

    [Fact]
    public async Task A_log_the_app_is_writing_is_still_read()
    {
        var folder = Log(["INFO Started"]);
        await using var writer = new FileStream(Path.Combine(folder, DiagnosticsBundle.AppLogFile), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);

        Assert.Equal("INFO Started", FeedbackMessage.LogTail(folder));
    }

    [Theory]
    [InlineData(HttpStatusCode.Created)]
    [InlineData(HttpStatusCode.OK)]
    public async Task A_stored_message_and_a_repeated_one_are_both_sent(HttpStatusCode status)
    {
        _site.Status = status;

        Assert.Equal(FeedbackOutcome.Sent, await Client().SendAsync(Message()));

        Assert.NotNull(_journal[SiteService.Feedback].LastSuccess);
        Assert.False(_journal[SiteService.Feedback].Failing);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"code":"INVALID_FEEDBACK","message":"kind"}}""", FeedbackOutcome.Refused, "INVALID_FEEDBACK")]
    [InlineData(HttpStatusCode.BadRequest, "", FeedbackOutcome.Refused, "HTTP_400")]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, """{"error":{"code":"TOO_LARGE"}}""", FeedbackOutcome.TooLarge, "TOO_LARGE")]
    [InlineData(HttpStatusCode.TooManyRequests, "", FeedbackOutcome.RateLimited, "RATE_LIMITED")]
    [InlineData(HttpStatusCode.NotFound, "<html>Not found</html>", FeedbackOutcome.NotAvailable, "NOT_AVAILABLE")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "", FeedbackOutcome.Failed, "SERVER_ERROR")]
    [InlineData(HttpStatusCode.Forbidden, "", FeedbackOutcome.Failed, "HTTP_403")]
    // A success status that does not name the stored id is not a stored message.
    [InlineData(HttpStatusCode.OK, "<html>Welcome</html>", FeedbackOutcome.Failed, "BAD_RESPONSE")]
    [InlineData(HttpStatusCode.Created, """{"data":{"id":"another"}}""", FeedbackOutcome.Failed, "BAD_RESPONSE")]
    [InlineData(HttpStatusCode.Created, "[]", FeedbackOutcome.Failed, "BAD_RESPONSE")]
    public async Task An_answer_that_is_not_a_stored_message_says_why(HttpStatusCode status, string body, FeedbackOutcome expected, string code)
    {
        (_site.Status, _site.Body) = (status, body);

        Assert.Equal(expected, await Client().SendAsync(Message()));

        var record = _journal[SiteService.Feedback];
        Assert.True(record.Failing);
        Assert.Equal(code, record.LastError);
    }

    [Fact]
    public async Task No_network_and_no_answer_in_time_are_offline()
    {
        _site.Throws = new HttpRequestException("offline");
        Assert.Equal(FeedbackOutcome.Offline, await Client().SendAsync(Message()));
        Assert.Equal("OFFLINE", _journal[SiteService.Feedback].LastError);

        // HttpClient reports its own time limit as a cancellation the caller did not ask for.
        _site.Throws = new TaskCanceledException("timeout");
        Assert.Equal(FeedbackOutcome.Offline, await Client().SendAsync(Message()));
    }

    [Fact]
    public async Task The_callers_own_cancellation_is_not_a_failed_send()
    {
        using var closed = new CancellationTokenSource();
        await closed.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client().SendAsync(Message(), closed.Token));

        Assert.Equal(SiteServiceRecord.Empty, _journal[SiteService.Feedback]);
        Assert.Empty(_site.Requests);
    }

    [Fact]
    public async Task A_resend_carries_the_same_id_and_nothing_is_sent_by_itself()
    {
        _site.Status = HttpStatusCode.ServiceUnavailable;
        var client = Client();
        var message = Message();

        await client.SendAsync(message);
        Assert.Single(_site.Requests);

        _site.Status = HttpStatusCode.OK;
        Assert.Equal(FeedbackOutcome.Sent, await client.SendAsync(message));
        Assert.Equal([Id, Id], _site.Requests.Select(r => JsonDocument.Parse(r.Body).RootElement.GetProperty("id").GetString()));
        Assert.False(_journal[SiteService.Feedback].Failing);
    }

    private sealed record Sent(HttpMethod Method, string Url, string? ContentType, bool Authorized, string Body);

    /// <summary>The site: answers a stored message as the contract says (the sent id back) unless told otherwise.</summary>
    private sealed class FakeSite : HttpMessageHandler
    {
        public HttpStatusCode Status { get; set; } = HttpStatusCode.Created;

        /// <summary>The answer's body; null answers <c>{"data":{"id":…}}</c> with the id of the request.</summary>
        public string? Body { get; set; }

        public Exception? Throws { get; set; }

        public List<Sent> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (Throws is not null)
            {
                throw Throws;
            }

            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Requests.Add(new Sent(request.Method, request.RequestUri!.ToString(), request.Content.Headers.ContentType?.ToString(), request.Headers.Authorization is not null, body));
            var id = JsonDocument.Parse(body).RootElement.GetProperty("id").GetString();
            return new HttpResponseMessage(Status) { Content = new StringContent(Body ?? JsonSerializer.Serialize(new { data = new { id } })) };
        }
    }
}
