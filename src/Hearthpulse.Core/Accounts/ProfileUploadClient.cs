using System.Net.Http.Headers;

namespace Hearthpulse.Core.Accounts;

/// <summary>
/// The site's answer to one <c>tracker/events/batch</c> call, with the pause it asked for (<c>Retry-After</c>, on a 429
/// or a 503) when it named one.
/// </summary>
public sealed record ProfileUploadAnswer(TrackerBatchAnswer Answer, TimeSpan? RetryAfter);

/// <summary>
/// <c>POST tracker/events/batch</c> for <see cref="ProfileUploader"/>: the same call as
/// <see cref="AccountClient.PostEventsAsync"/>, but it also reads the answer's <c>Retry-After</c> header, so a rate limit
/// or a maintenance window is waited out as the site asks. Built on the HTTP client of the account's site; a client made
/// from an <see cref="AccountClient"/> alone (tests, older hosts) goes through it and never sees the header.
/// </summary>
public sealed class ProfileUploadClient
{
    private readonly HttpClient? _http;
    private readonly AccountClient? _account;

    /// <param name="http">The app's HTTP client.</param>
    /// <param name="baseUri">The site API the account signs in to (<see cref="AccountClient.BaseUri"/>).</param>
    public ProfileUploadClient(HttpClient http, Uri baseUri)
    {
        _http = http;
        BaseUri = baseUri;
    }

    /// <summary>Through <see cref="AccountClient.PostEventsAsync"/>: no <c>Retry-After</c>.</summary>
    public ProfileUploadClient(AccountClient account)
    {
        _account = account;
        BaseUri = account.BaseUri;
    }

    public Uri BaseUri { get; }

    /// <summary>
    /// Sends one batch. Any HTTP answer comes back with its status; only a failed transport throws
    /// (<c>OFFLINE</c>, an internal <see cref="AccountException"/>).
    /// </summary>
    /// <param name="nowUtc">The caller's clock, to turn a <c>Retry-After</c> date into a wait.</param>
    public async Task<ProfileUploadAnswer> PostAsync(string accessToken, string json, DateTime nowUtc, CancellationToken cancellationToken = default)
    {
        if (_http is null)
        {
            return new ProfileUploadAnswer(await _account!.PostEventsAsync(accessToken, json, cancellationToken).ConfigureAwait(false), null);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(BaseUri, "tracker/events/batch"))
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        try
        {
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return new ProfileUploadAnswer(TrackerBatchAnswer.Parse(status, body), RetryAfter(response.Headers.RetryAfter, nowUtc));
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new AccountException("OFFLINE", ex.Message);
        }
    }

    /// <summary>The header as a wait from now: seconds, or an HTTP date; null when absent or already past.</summary>
    internal static TimeSpan? RetryAfter(RetryConditionHeaderValue? header, DateTime nowUtc)
    {
        var wait = header switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } => date.UtcDateTime - nowUtc,
            _ => (TimeSpan?)null,
        };
        return wait > TimeSpan.Zero ? wait : null;
    }
}
