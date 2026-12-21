using System.Globalization;

namespace Hearthpulse.Core.Accounts;

public sealed partial class ProfileUploader
{
    private async Task<TimeSpan> SendDueAsync(CancellationToken cancellationToken)
    {
        if (!_enabled())
        {
            // Turned off: what was waiting is not sent later either.
            _queue.ClearPending();
            _halt = null;
            SetStatus(StatusKind.None);
            return Idle;
        }

        var generation = Interlocked.Read(ref _sendGeneration);
        if (Adopt() is not { } session)
        {
            SetStatus(StatusKind.None);
            return Idle;
        }

        if (_halt is not null)
        {
            if (_haltSession == session)
            {
                // Stopped until the player retries; a new game still waits in the queue meanwhile.
                SetStatus(_queue.PendingCount > 0 ? StatusKind.Halted : StatusKind.Done);
                return Idle;
            }

            // Another sign-in (a new token, maybe with the scope the site wanted): try again.
            _halt = null;
            _haltSession = null;
        }

        var now = UtcNow();
        var until = Later(_retryAt, _serverRetryAt);
        if (now < until)
        {
            return until - now;
        }

        var sent = 0;
        var renewed = false;
        while (true)
        {
            if (!CanSend(session, generation)) return Idle;
            FillFromBackfill(session, generation);
            now = UtcNow();
            var batch = _queue.NextBatch(now, MaxBatchEvents, MaxBatchBytes, session.AccountId);
            if (batch.Count == 0)
            {
                var pending = _queue.PendingCount;
                SetStatus(pending > 0 ? StatusKind.Waiting : sent > 0 || _state.Kind != StatusKind.None ? StatusKind.Done : StatusKind.None);
                return _queue.NextDue() is { } due && due > now ? Min(due - now, Idle) : Idle;
            }

            var before = _queue.PendingCount;
            var outcome = await SendAsync(batch, session, generation, () => renewed, () => renewed = true, cancellationToken).ConfigureAwait(false);
            if (outcome is { } wait)
            {
                return wait;
            }

            sent += Math.Max(0, before - _queue.PendingCount);
            if (_queue.PendingCount > 0 || Backfilling)
            {
                // The count and the backfill's progress move batch by batch.
                SetStatus(StatusKind.Waiting);
            }
        }
    }

    /// <summary>
    /// Sends one batch and settles what the answer names. A refused batch is split: a 413 into halves, a 400/422 into
    /// single events; a single event refused alone is parked. Returns a wait when sending must stop for now, null to go on.
    /// </summary>
    private async Task<TimeSpan?> SendAsync(IReadOnlyList<QueuedEvent> batch, AccountSession session, long generation, Func<bool> renewed,
        Action markRenewed, CancellationToken cancellationToken)
    {
        ProfileUploadAnswer reply;
        string? refreshed = null;
        while (true)
        {
            if (!CanSend(session, generation)) return Idle;
            var token = refreshed ?? await _accessToken(session, cancellationToken).ConfigureAwait(false);
            if (!CanSend(session, generation)) return Idle;
            if (token is null)
            {
                return Backoff("NO_TOKEN");
            }

            try
            {
                reply = await _client.PostAsync(token, Body(batch.Select(b => b.Event)), UtcNow(), cancellationToken).ConfigureAwait(false);
            }
            catch (AccountException ex)
            {
                return Backoff(ex.Code);
            }

            if (!CanSend(session, generation)) return Idle;

            // The site did not take a token the account still thought valid (revoked, clock skew): the provider renews it
            // once (single-flight: a refresh under way is waited for, not repeated), and the same batch goes again with
            // the new token, once. A second 401 pauses like an outage. Events are never dropped for a 401.
            if (reply.Answer.Status == 401 && !renewed() && _tokens is not null && UtcNow() - _lastRenewal >= RenewEvery)
            {
                markRenewed();
                _lastRenewal = UtcNow();
                Diag.Info("profile upload: the site did not take the token (401), refreshing it");
                try
                {
                    refreshed = await _tokens.ForceRefreshAsync(token, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Diag.Error("profile upload: refreshing the token failed", ex);
                }

                if (!CanSend(session, generation)) return Idle;
                if (refreshed is null)
                {
                    return Backoff("NO_TOKEN");
                }

                continue;
            }

            break;
        }

        var answer = reply.Answer;
        if (answer.Answered)
        {
            // Whatever the answer names is settled. An event it does not name (it should not happen) is retried later.
            var named = new HashSet<string>(answer.Accepted.Concat(answer.Rejected.Select(r => r.EventId)), StringComparer.OrdinalIgnoreCase);
            if (!batch.Any(b => named.Contains(b.Event.EventId)))
            {
                return Backoff("BAD_RESPONSE");
            }

            Record(answer, batch);
            var rejected = answer.Rejected.GroupBy(r => r.EventId, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Code, StringComparer.OrdinalIgnoreCase);
            var warned = answer.Warnings.GroupBy(r => r.EventId, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Code, StringComparer.OrdinalIgnoreCase);
            _queue.Settle(batch.Where(b => named.Contains(b.Event.EventId)).Select(b => (b.Event.EventId, b.Version,
                rejected.TryGetValue(b.Event.EventId, out var r) ? ProfileUploadQueue.Rejected(r)
                : warned.TryGetValue(b.Event.EventId, out var w) ? ProfileUploadQueue.Warned(w)
                : (string?)null)), session.AccountId);
            _failures = 0;
            _serverRetryAt = DateTime.MinValue;
            return null;
        }

        if (answer.Status is 400 or 413 or 422)
        {
            // The batch itself is refused: retrying it as is would fail forever. A single event is parked; a batch too
            // large goes again in halves, one with a bad event one event at a time to find it.
            if (batch.Count == 1)
            {
                Park(batch[0], answer, session.AccountId);
                return null;
            }

            IEnumerable<IReadOnlyList<QueuedEvent>> parts = answer.Status == 413
                ? [batch.Take(batch.Count / 2).ToList(), batch.Skip(batch.Count / 2).ToList()]
                : batch.Select(b => (IReadOnlyList<QueuedEvent>)[b]);
            foreach (var part in parts)
            {
                if (await SendAsync(part, session, generation, renewed, markRenewed, cancellationToken).ConfigureAwait(false) is { } wait)
                {
                    return wait;
                }
            }

            return null;
        }

        return Fail(answer, reply.RetryAfter, session);
    }

    /// <summary>
    /// A failed batch: a passing failure (no answer object, 401, 408, 425, 429, 5xx) pauses; any other 4xx stops sending
    /// until the player retries. Nothing is dropped either way.
    /// </summary>
    private TimeSpan Fail(TrackerBatchAnswer answer, TimeSpan? retryAfter, AccountSession session)
    {
        var code = FailureCode(answer);
        return answer.Status switch
        {
            401 => Backoff("UNAUTHORIZED"),
            408 or 425 or 429 or >= 500 or (>= 200 and < 300) => Backoff(code, retryAfter),
            >= 400 and < 500 => Halt(code, session),
            _ => Backoff(code, retryAfter),
        };
    }

    private void Park(QueuedEvent item, TrackerBatchAnswer answer, string owner)
    {
        var code = answer.Status == 413 ? "TOO_LARGE" : answer.ErrorCode ?? AccountService.StatusCode(answer.Status);
        if (_queue.Park(item, code, UtcNow(), owner))
        {
            _activity?.Succeeded(SiteService.Games);
            Diag.Info($"profile upload: {item.Event.Type} {item.Event.EventId} refused on its own and kept aside: HTTP {answer.Status.ToString(CultureInfo.InvariantCulture)} {code}");
        }
    }

    // Logs and counts what the site rejected, and what it stored without statistics (warnings): either is final for the
    // id, so both are mapping bugs or limits to look at here.
    private void Record(TrackerBatchAnswer answer, IReadOnlyList<QueuedEvent> batch)
    {
        string TypeOf(string id) =>
            batch.FirstOrDefault(b => b.Event.EventId.Equals(id, StringComparison.OrdinalIgnoreCase))?.Event.Type ?? "event";

        foreach (var rejected in answer.Rejected)
        {
            _refused++;
            Diag.Info($"profile upload: {TypeOf(rejected.EventId)} {rejected.EventId} rejected: {rejected.Code}{Field(rejected.Field)}");
        }

        foreach (var warning in answer.Warnings)
        {
            _withoutStatistics++;
            Diag.Info($"profile upload: {TypeOf(warning.EventId)} {warning.EventId} stored without statistics: {warning.Code}{Field(warning.Field)}");
        }

        // Kept across restarts for the account center (the counts above are since the start only).
        _activity?.CountGames(answer.Accepted.Count, answer.Rejected.Count, answer.Warnings.Count);
        _activity?.Succeeded(SiteService.Games);
    }

    private static string Field(string? field) => field is { } f ? " (" + f + ")" : string.Empty;

    /// <summary>
    /// Why a batch answer pauses sending, for the journal: a 5xx is the site failing for now (<c>SERVER_ERROR</c>) even
    /// when its body names a code; otherwise the site's code, else <c>HTTP_4xx</c>.
    /// </summary>
    private static string FailureCode(TrackerBatchAnswer answer)
    {
        if (answer.ErrorCode is { Length: > 0 } code)
        {
            Diag.Info($"profile upload: HTTP {answer.Status.ToString(CultureInfo.InvariantCulture)} {code}");
        }

        return answer.Status >= 500 || answer.ErrorCode is not { Length: > 0 }
            ? AccountService.StatusCode(answer.Status)
            : answer.ErrorCode;
    }
}
