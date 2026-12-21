using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Updates;

namespace Hearthpulse.Core.Diagnostics;

/// <summary>How sending a feedback message ended.</summary>
public enum FeedbackOutcome
{
    /// <summary>The site stored it (or had it already: a resend with the same id).</summary>
    Sent,

    /// <summary>The site was not reached: no network, or no answer in time.</summary>
    Offline,

    /// <summary>The site has no feedback route yet (404).</summary>
    NotAvailable,

    /// <summary>Too many messages from this address within the hour (429).</summary>
    RateLimited,

    /// <summary>The message is larger than the site takes (413).</summary>
    TooLarge,

    /// <summary>The site refused the message as malformed (400).</summary>
    Refused,

    /// <summary>Anything else: the site's own error, or an answer that does not confirm the message was stored.</summary>
    Failed,
}

/// <summary>
/// Sends a feedback message to hearthpulse.net (<c>POST feedback</c>, docs/report-a-problem.md, "Feedback"): only when
/// the player presses "Send", one attempt per press, with no sign-in attached. Nothing is queued or sent again by
/// itself. The result goes to the account center's journal; only the caller's own cancellation is thrown.
/// </summary>
public sealed class FeedbackClient(HttpClient http, Uri endpoint, AccountActivity? activity = null)
{
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(20);

    /// <summary>The app's client for feedback, made at the first send: it honours an isolated run and carries no sign-in.</summary>
    private static readonly Lazy<HttpClient> AppHttp = new(() => Hosting.AppServices.CreateHttp(UpdateService.CurrentVersion));

    /// <summary>The app's sender: the site's address (or HEARTHPULSE_SITE_API) and the account center's journal, if any.</summary>
    public static FeedbackClient ForApp(AccountActivity? activity) =>
        new(AppHttp.Value, new Uri(AccountClient.ResolveBaseUri(), "feedback"), activity);

    public async Task<FeedbackOutcome> SendAsync(FeedbackMessage message, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);
        cancellationToken.ThrowIfCancellationRequested();
        int status;
        string body;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(SendTimeout);
            using var content = new StringContent(message.ToJson(), Encoding.UTF8);
            content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await http.PostAsync(endpoint, content, timeout.Token).ConfigureAwait(false);
            status = (int)response.StatusCode;
            body = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // No answer within SendTimeout is "not reached" too; the caller's own cancellation goes up to it.
            Diag.Info($"feedback: not sent ({ex.GetType().Name})");
            activity?.Failed(SiteService.Feedback, "OFFLINE");
            return FeedbackOutcome.Offline;
        }

        if (status is >= 200 and < 300 && Stored(body, message.Id))
        {
            Diag.Info("feedback: sent");
            activity?.Succeeded(SiteService.Feedback);
            return FeedbackOutcome.Sent;
        }

        var (outcome, code) = status switch
        {
            // A success status without the stored id is not a stored message (a proxy's page, another service).
            >= 200 and < 300 => (FeedbackOutcome.Failed, "BAD_RESPONSE"),
            400 or 422 => (FeedbackOutcome.Refused, AccountClient.ErrorCodeOf(body) ?? AccountService.StatusCode(status)),
            413 => (FeedbackOutcome.TooLarge, "TOO_LARGE"),
            404 => (FeedbackOutcome.NotAvailable, AccountService.StatusCode(status)),
            429 => (FeedbackOutcome.RateLimited, AccountService.StatusCode(status)),
            _ => (FeedbackOutcome.Failed, AccountService.StatusCode(status)),
        };
        // The code may be the site's own text: cleaned before it reaches the log, as the journal cleans it.
        Diag.Info($"feedback: the site answered {status} ({AccountActivity.CleanCode(code)})");
        activity?.Failed(SiteService.Feedback, code);
        return outcome;
    }

    /// <summary>The site's answer to a stored message: <c>{"data":{"id":"…"}}</c> with the id that was sent.</summary>
    private static bool Stored(string body, string id)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("data", out var data)
                && string.Equals(AccountClient.Text(data, "id"), id, StringComparison.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
