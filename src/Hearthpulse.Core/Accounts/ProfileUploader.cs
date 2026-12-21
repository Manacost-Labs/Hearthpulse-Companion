using System.Globalization;
using System.Text.Json.Nodes;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.Core.Accounts;

/// <summary>
/// Sends finished games to the player's profile on hearthpulse.net («My statistics»), through
/// <c>POST tracker/events/batch</c> with the account's device-flow token (scope <c>tracker.write</c>). Mapping and
/// rules: docs/profile-upload.md.
/// </summary>
/// <remarks>
/// Only while the player is signed in and <see cref="AppSettings.UploadGamesToProfile"/> is on (on by default, the
/// switch in Settings → Account turns it off): a game that ends otherwise is not queued, and turning it off drops what waits. Past games
/// go only when the player asks (<see cref="StartBackfill"/>), read from the history a page at a time. The site keeps the
/// first copy of an event id forever, so every event is checked with <see cref="ProfileEventSchema"/> first and a failing
/// one is logged instead of sent, and a Battlegrounds game waits for its new rating up to <see cref="RatingWait"/> after
/// it ended (counted from the history row, so the wait survives a restart). Events wait in
/// <see cref="ProfileUploadQueue"/> and go out in batches within the site's limits. What each answer does
/// (docs/profile-upload.md): an outage, a 429 or a 5xx pauses with a growing, jittered wait (at least the site's
/// <c>Retry-After</c>); a 401 renews the session once and sends again, else pauses with the events kept; a 413 splits the
/// batch in halves and a 400/422 sends it one event at a time, and a single event refused alone is parked (kept, shown,
/// sent again by <see cref="RetryNow"/>); any other 4xx for the whole batch stops sending until <see cref="RetryNow"/>, a
/// new sign-in or a restart, with every event kept. Events the site rejects, or stores without statistics
/// (<c>warnings</c>), are logged and counted in <see cref="Status"/>, never retried. Runs on its own task, never on the
/// log thread or the UI thread.
/// </remarks>
public sealed partial class ProfileUploader : IDisposable
{
    /// <summary>The site takes 1-50 events per call.</summary>
    public const int MaxBatchEvents = 50;

    /// <summary>Bytes per call we allow ourselves; the site's limit is 5 MiB per request, 32 KiB per game event.</summary>
    public const int MaxBatchBytes = 1024 * 1024;

    /// <summary>History rows a backfill reads at a time, and the queue length below which it reads the next page.</summary>
    public const int BackfillPage = 1_000;

    /// <summary>How long after its end a Battlegrounds game waits for the rating read after it (the session waits 120 s).</summary>
    public static readonly TimeSpan RatingWait = TimeSpan.FromSeconds(130);

    /// <summary>The longest <c>Retry-After</c> honoured; a longer one (a misconfigured proxy) is cut to it.</summary>
    public static readonly TimeSpan MaxRetryAfter = TimeSpan.FromHours(6);

    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MaxRetry = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Idle = TimeSpan.FromMinutes(15);

    // A 401 forces a token refresh at most this often; between refreshes a 401 only pauses.
    private static readonly TimeSpan RenewEvery = TimeSpan.FromMinutes(5);

    private readonly ProfileUploadClient _client;
    private readonly IAccessTokenProvider? _tokens;
    private readonly Func<AccountSession, CancellationToken, Task<string?>> _accessToken;
    private readonly Func<AccountSession?> _accountSession;
    private readonly Func<bool> _enabled;
    private readonly HistoryStore _history;
    private readonly ProfileUploadQueue _queue;
    private readonly AccountActivity? _activity;
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Deliberately not disposed: the loop may still be using it while it winds down after Dispose cancels _stop.")]
    private readonly SemaphoreSlim _wake = new(0, int.MaxValue);
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Deliberately not disposed: the loop may still be using it while it winds down after Dispose cancels _stop.")]
    private readonly SemaphoreSlim _pass = new(1, 1);
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Deliberately not disposed: the loop may still be using it while it winds down after Dispose cancels _stop.")]
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;
    private int _failures;
    private DateTime _retryAt = DateTime.MinValue;
    private DateTime _serverRetryAt = DateTime.MinValue;
    private DateTime _lastRenewal = DateTime.MinValue;
    private string? _halt;
    private AccountSession? _haltSession;
    private (int Done, int Total)? _backfillProgress;
    private StatusState _state = new(StatusKind.None, 0, false, 0, 0, 0, 0, 0, null, null);
    private int _withoutStatistics;
    private int _refused;
    private int _notSent;
    private long _sendGeneration;
    private readonly Lock _queueChange = new();

    /// <param name="client">The site API (its base URL is the one the account signs in to).</param>
    /// <param name="accessToken">A token for the requested sign-in only, or null when it is gone or offline.</param>
    /// <param name="accountSession">The current named sign-in, or null while there is none.</param>
    /// <param name="enabled">Whether the player wants games sent (the setting).</param>
    /// <param name="history">The game history the events are built from.</param>
    /// <param name="queue">Where events wait (by default <c>profile-upload.json</c> in the data folder).</param>
    /// <param name="activity">The account center's journal: sends, refusals, pauses and their reason (none: not recorded).</param>
    public ProfileUploader(AccountClient client, Func<AccountSession, CancellationToken, Task<string?>> accessToken, Func<AccountSession?> accountSession,
        Func<bool> enabled, HistoryStore history, ProfileUploadQueue? queue = null, AccountActivity? activity = null)
        : this(new ProfileUploadClient(client), accessToken, accountSession, enabled, history, queue, activity)
    {
    }

    /// <param name="client">The batch call (with <c>Retry-After</c> when built on an HTTP client).</param>
    /// <param name="accessToken">A token for the requested sign-in only, or null when it is gone or offline.</param>
    /// <param name="accountSession">The current named sign-in, or null while there is none.</param>
    /// <param name="enabled">Whether the player wants games sent (the setting).</param>
    /// <param name="history">The game history the events are built from.</param>
    /// <param name="queue">Where events wait (by default <c>profile-upload.json</c> in the data folder).</param>
    /// <param name="activity">The account center's journal: sends, refusals, pauses and their reason (none: not recorded).</param>
    /// <param name="tokens">
    /// The account's token provider for a 401: <see cref="IAccessTokenProvider.ForceRefreshAsync"/> with the rejected
    /// token (it waits for a refresh under way, single-flight), then the same batch goes once more with the new token.
    /// None: a 401 only pauses. The uploader never stores or logs tokens.
    /// </param>
    public ProfileUploader(ProfileUploadClient client, Func<AccountSession, CancellationToken, Task<string?>> accessToken, Func<AccountSession?> accountSession,
        Func<bool> enabled, HistoryStore history, ProfileUploadQueue? queue = null, AccountActivity? activity = null,
        IAccessTokenProvider? tokens = null)
    {
        _activity = activity;
        _client = client;
        _tokens = tokens;
        _accessToken = accessToken;
        _accountSession = accountSession;
        _enabled = enabled;
        _history = history;
        _queue = queue ?? new ProfileUploadQueue(Path.Combine(AppPaths.Root, "profile-upload.json"));
    }

    /// <summary>
    /// An uploader on any <see cref="IAccessTokenProvider"/>: every batch asks it for a valid token (waiting for a refresh
    /// under way) and a 401 forces one refresh. The sign-in is checked again after each token, so a token never serves
    /// another sign-in's queue.
    /// </summary>
    public ProfileUploader(ProfileUploadClient client, IAccessTokenProvider tokens, Func<AccountSession?> accountSession, Func<bool> enabled,
        HistoryStore history, ProfileUploadQueue? queue = null, AccountActivity? activity = null)
        : this(client, (_, cancellationToken) => tokens.GetValidAccessTokenAsync(cancellationToken), accountSession, enabled, history, queue, activity, tokens)
    {
    }

    /// <summary>
    /// The account service's view of the same thing, for the hosts. With <paramref name="http"/> the batch call reads
    /// <c>Retry-After</c>. Tokens come from the account (<see cref="IAccessTokenProvider"/>): bound to the sign-in that
    /// started the pass, and a 401 forces one single-flight refresh before the batch goes again.
    /// </summary>
    public static ProfileUploader For(AccountClient client, AccountService account, Func<bool> enabled, HistoryStore history, HttpClient? http = null) =>
        new(http is null ? new ProfileUploadClient(client) : new ProfileUploadClient(http, client.BaseUri), account.GetAccessTokenForSessionAsync,
            () => account.Session, enabled, history, activity: account.Activity, tokens: account);

    /// <summary>Hero skins to base heroes (<c>CardDb.BaseHeroId</c>), so the site's hero stats match the global ones.</summary>
    public Func<string, string>? BaseHero { get; set; }

    /// <summary>Card ids by dbf id (<c>CardDb</c>), so an Arena run's score carries its final deck.</summary>
    public Func<int, string?>? CardIdOfDbf { get; set; }

    /// <summary>UTC clock; tests move it.</summary>
    internal Func<DateTime> UtcNow { get; init; } = () => DateTime.UtcNow;

    /// <summary><see cref="BackfillPage"/>; tests make it small.</summary>
    internal int BackfillPageSize { get; init; } = BackfillPage;

    /// <summary>0-1 spread of each pause (up to a fifth longer), so many apps do not come back at the same second; tests pin it.</summary>
    internal Func<double> Jitter { get; init; } = Random.Shared.NextDouble;

    /// <summary>Raised (on any thread) when <see cref="Status"/> changes.</summary>
    public event Action? StatusChanged;

    /// <summary>
    /// One line for the Settings card: games waiting (and whether past games follow), the last send, why sending waits,
    /// and how many games since the start went without statistics or were refused. Built on each read in the interface
    /// language, so it follows a language change.
    /// </summary>
    public string Status => Describe(_state);

    public int PendingCount => _queue.PendingCount;

    /// <summary>Games the site refused on their own (too large, unreadable): kept aside until <see cref="RetryNow"/>.</summary>
    public int ParkedCount => _queue.ParkedCount;

    /// <summary>The site's code for the latest parked game ("TOO_LARGE", "INVALID_EVENT"...), or null.</summary>
    public string? ParkedCode => _queue.LastParkedCode;

    /// <summary>Games pushed out of the full queue since the player last started a backfill (they stay in the history).</summary>
    public int DroppedCount => _queue.DroppedCount;

    /// <summary>
    /// Why sending stopped until the player retries (a 4xx for the whole batch: <c>HTTP_403</c>, <c>NOT_AVAILABLE</c>,
    /// the site's code...), or null while it has not.
    /// </summary>
    public string? Halted => _halt;

    /// <summary>Whether a backfill is still reading past games from the history.</summary>
    public bool Backfilling => _queue.BackfillAfter is not null;

    /// <summary>
    /// How far the backfill has read the history (rows read, rows in all), once it has read a page; null otherwise.
    /// </summary>
    public (int Done, int Total)? BackfillProgress => Backfilling ? _backfillProgress : null;

    /// <summary>When sending tries again after a failure (UTC); null while it is not paused.</summary>
    public DateTime? RetryAt => Later(_retryAt, _serverRetryAt) is var at && at > UtcNow() ? at : null;

    /// <summary>Whether the player has something to retry: a stop, a pause, or parked games.</summary>
    public bool CanRetry => _halt is not null || RetryAt is not null || ParkedCount > 0;

    /// <summary>
    /// Where one game of the history stands with the profile, for its marker in History: sent (with or without
    /// statistics), waiting, parked or refused with the site's code, not sent and why, or not sent yet.
    /// </summary>
    public ProfileGameSync SyncOf(GameRecord game)
    {
        if (ProfileEvents.SkipReason(game) is { } reason)
        {
            return new ProfileGameSync(ProfileGameState.Skipped, reason);
        }

        var state = _accountSession() is { AccountId.Length: > 0 } session && _queue.Owner == session.AccountId
            ? _queue.StateOf(ProfileEvents.GameEventId(game))
            : default;
        return state.State switch
        {
            ProfileSyncState.Sent => new(ProfileGameState.Sent, null),
            ProfileSyncState.SentWithoutStatistics => new(ProfileGameState.SentWithoutStatistics, state.Code),
            ProfileSyncState.Refused => new(ProfileGameState.Refused, state.Code),
            ProfileSyncState.Parked => new(ProfileGameState.Parked, state.Code),
            ProfileSyncState.Queued => new(_halt is not null || RetryAt is not null ? ProfileGameState.Paused : ProfileGameState.Queued, _halt),
            _ when !_enabled() => new(ProfileGameState.Off, null),
            _ when _accountSession() is not { AccountId.Length: > 0 } => new(ProfileGameState.SignedOut, null),
            _ when ProfileEvents.ForGame(game, BaseHero) is { } e && ProfileEventSchema.Validate(e, UtcNow()) is { } field =>
                new(ProfileGameState.Skipped, "INVALID:" + field),
            _ => new(ProfileGameState.NotYet, null),
        };
    }

    /// <summary>
    /// The player's "Retry": a stop or a pause ends (a <c>Retry-After</c> the site named still holds), parked games go back
    /// in the queue, and the sender looks at it now.
    /// </summary>
    public void RetryNow()
    {
        var parked = 0;
        lock (_queueChange)
        {
            _halt = null;
            _haltSession = null;
            _failures = 0;
            _retryAt = DateTime.MinValue;
            if (Active && Adopt() is { } session)
            {
                parked = _queue.Unpark(UtcNow(), session.AccountId);
                _queue.Flush();
            }
        }

        Diag.Info($"profile upload: retry asked, {parked.ToString(CultureInfo.InvariantCulture)} parked games queued again");
        SetStatus(_queue.PendingCount > 0 ? StatusKind.Waiting : _state.Kind);
        _wake.Release();
    }

    /// <summary>Whether sending is possible right now (signed in to a named account and the setting on).</summary>
    public bool Active => _enabled() && _accountSession() is { AccountId.Length: > 0 };

    /// <summary>Starts the background sender.</summary>
    public void Start()
    {
        _loop ??= Task.Run(() => LoopAsync(_stop.Token));
        Kick();
    }

    /// <summary>Asks the sender to look at the queue now (signed in, setting turned on, a game queued).</summary>
    public void Kick()
    {
        lock (_queueChange)
        {
            if (!_enabled())
            {
                // Even an off/on toggle while a request or history read waits invalidates its unsent batch.
                Interlocked.Increment(ref _sendGeneration);
                _queue.ClearPending();
            }
        }
        _retryAt = DateTime.MinValue;
        _wake.Release();
    }

    /// <summary>
    /// A game ended (or its rating arrived: the session raises the same outcome again with <c>RatingAfter</c>). Reads the
    /// row from the history and queues its event; a Battlegrounds game still waiting for its rating is held back.
    /// The Battlegrounds picks (<c>offers</c>) come from the live outcome: the history row has none, so a backfill sends none.
    /// </summary>
    public void OnGameFinished(GameOutcome outcome)
    {
        var generation = Interlocked.Read(ref _sendGeneration);
        if (outcome.Key is not { } key || !Active)
        {
            return;
        }

        try
        {
            if (_history.Game(key) is not { } game || Adopt() is not { } session)
            {
                return;
            }

            if (game.Mode == "Arena")
            {
                var arena = _history.Recent(200, "Arena");
                Queue(ProfileEvents.ForArena(arena.Select(g => g.Key == key ? game : g), new HashSet<string> { key }, CardIdOfDbf).Select(e => (e, (GameRecord?)null)), session, generation);
            }
            else if (ProfileEvents.ForGame(game, BaseHero, outcome.Details?.Choices) is { } e)
            {
                Queue([(e, game)], session, generation);
            }

            _queue.Flush();
            Kick();
        }
        catch (Exception ex)
        {
            Diag.Error("profile upload: queuing a game failed", ex);
        }
    }

    /// <summary>
    /// Starts sending every past game of the history the site has not settled yet (the Settings button). The history is
    /// read a page at a time while the queue drains; <see cref="Status"/> shows the progress. False when signed out or the
    /// setting is off.
    /// </summary>
    public bool StartBackfill()
    {
        lock (_queueChange)
        {
            if (!Active || Adopt() is null)
            {
                return false;
            }

            // The games the full queue pushed out are in the history: this backfill sends them.
            _queue.ForgetDropped();
            if (_queue.BackfillAfter is null)
            {
                _queue.BackfillAfter = 0;
                _backfillProgress = null;
                Diag.Info("profile upload: backfill started");
            }

            _queue.Flush();
        }

        Kick();
        return true;
    }

    /// <summary>
    /// Sends what is due, batch after batch, until the queue is empty, nothing more is due, or a send fails. Returns how
    /// long to wait before the next pass. The background loop calls it; tests call it directly.
    /// </summary>
    internal async Task<TimeSpan> PassAsync(CancellationToken cancellationToken)
    {
        await _pass.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await SendDueAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _queue.Flush();
            _pass.Release();
        }
    }

    // Checks each event against the site's schema, then queues it; a Battlegrounds game without its new rating waits
    // until RatingWait after its end.
    private void Queue(IEnumerable<(ProfileEvent Event, GameRecord? Game)> events, AccountSession session, long generation)
    {
        var now = UtcNow();
        var due = new List<ProfileEvent>();
        var delayed = new List<(ProfileEvent Event, DateTime Until)>();
        foreach (var (e, game) in events)
        {
            if (ProfileEventSchema.Validate(e, now) is { } field)
            {
                _notSent++;
                Diag.Info($"profile upload: {e.Type} {e.EventId} not sent, the site would not read its {field}");
                continue;
            }

            if (game is { IsBattlegrounds: true, RatingBefore: > 0, RatingAfter: null } && game.EndedAt.ToUniversalTime() + RatingWait is var until && until > now)
            {
                delayed.Add((e, until));
            }
            else
            {
                due.Add(e);
            }
        }

        // Mapping/history reads can outlive a sign-in or an off/on toggle. Commit only while the original pass
        // remains valid, under the same lock as opt-out, so a late enqueue cannot undo ClearPending.
        lock (_queueChange)
        {
            if (!CanSend(session, generation)) return;
            foreach (var (e, until) in delayed)
            {
                _queue.Enqueue([e], until, session.AccountId);
            }
            _queue.Enqueue(due, now, session.AccountId);
        }
    }

    // Tops the queue up from the history while a backfill runs: a page of rows at a time, until the queue holds a page's
    // worth of events or the history ends. Arena runs are built from all Arena games at once, on the first page.
    private void FillFromBackfill(AccountSession session, long generation)
    {
        while (CanSend(session, generation) && _queue.BackfillAfter is { } after && _queue.PendingCount < BackfillPageSize)
        {
            if (after == 0)
            {
                var arena = ProfileEvents.ForArena(_history.Recent(int.MaxValue, "Arena"), cardIdOfDbf: CardIdOfDbf);
                Queue(arena.Where(e => !_queue.Knows(e.EventId)).Select(e => (e, (GameRecord?)null)), session, generation);
            }

            var page = _history.PageForUpload(after, BackfillPageSize);
            Queue(page.Where(g => g.Mode != "Arena")
                .Select(g => (Event: ProfileEvents.ForGame(g, BaseHero), Game: g))
                .Where(x => x.Event is not null && !_queue.Knows(x.Event.EventId))
                .Select(x => (x.Event!, (GameRecord?)x.Game)), session, generation);
            lock (_queueChange)
            {
                if (!CanSend(session, generation)) return;
                _queue.BackfillAfter = page.Count < BackfillPageSize ? null : page[^1].Id;
                _queue.Flush();
            }

            if (_queue.BackfillAfter is { } read)
            {
                _backfillProgress = _history.UploadProgress(read);
            }

            if (_queue.BackfillAfter is null)
            {
                Diag.Info("profile upload: backfill has queued every past game");
            }
        }
    }

    internal static string Body(IEnumerable<ProfileEvent> batch) =>
        new JsonObject { ["events"] = new JsonArray([.. batch.Select(e => (JsonNode)e.ToJson())]) }.ToJsonString();

    // The queue belongs to the signed-in account; false while /me has not named it yet.
    private AccountSession? Adopt()
    {
        lock (_queueChange)
        {
            if (_accountSession() is not { AccountId.Length: > 0 } session)
            {
                return null;
            }

            _queue.Adopt(session.AccountId);
            return session;
        }
    }

    private bool CanSend(AccountSession session, long generation)
    {
        if (!_enabled())
        {
            _queue.ClearPending();
            return false;
        }

        return generation == Interlocked.Read(ref _sendGeneration)
            && _accountSession() == session && _queue.Owner == session.AccountId;
    }

    /// <summary>
    /// Pauses after a passing failure: 30 s doubling to 30 min, each up to a fifth longer at random, and never shorter than
    /// the <c>Retry-After</c> the site named (at most <see cref="MaxRetryAfter"/>). Everything stays queued.
    /// </summary>
    private TimeSpan Backoff(string reason, TimeSpan? retryAfter = null)
    {
        _failures++;
        var wait = Min(TimeSpan.FromTicks(FirstRetry.Ticks << Math.Min(_failures - 1, 10)), MaxRetry);
        wait += TimeSpan.FromTicks((long)(wait.Ticks * 0.2 * Math.Clamp(Jitter(), 0, 1)));
        var now = UtcNow();
        if (retryAfter is { } asked)
        {
            asked = Min(asked, MaxRetryAfter);
            _serverRetryAt = now + asked;
            wait = asked > wait ? asked : wait;
        }

        _retryAt = now + wait;
        _activity?.Failed(SiteService.Games, reason, _retryAt);
        Diag.Info($"profile upload: sending paused ({reason}), next try in {wait.TotalSeconds.ToString("0", CultureInfo.InvariantCulture)} s");
        SetStatus(StatusKind.Retrying);
        return wait;
    }

    /// <summary>
    /// Stops sending after a 4xx for the whole batch that a retry would only repeat (403, 404, 410...): every event stays
    /// queued, nothing is sent until <see cref="RetryNow"/>, another sign-in or a restart, and the account center says so.
    /// </summary>
    private TimeSpan Halt(string code, AccountSession session)
    {
        _halt = code;
        _haltSession = session;
        _activity?.Failed(SiteService.Games, code);
        Diag.Info($"profile upload: sending stopped ({code}) until retried; {_queue.PendingCount.ToString(CultureInfo.InvariantCulture)} games kept");
        SetStatus(StatusKind.Halted);
        return Idle;
    }

    private static DateTime Later(DateTime a, DateTime b) => a > b ? a : b;

    private static string Describe(StatusState s)
    {
        var text = s.Kind switch
        {
            StatusKind.Waiting or StatusKind.Retrying or StatusKind.Halted => string.Join(' ', new[]
            {
                Loc.P("Upload.Status.Waiting", s.Pending),
                s.Backfilling ? Loc.T("Upload.Status.MoreFollow") : null,
                s.Kind == StatusKind.Retrying ? Loc.T("Upload.Status.Retrying") : null,
                s.Kind == StatusKind.Halted ? Loc.T("Upload.Status.Halted") : null,
            }.OfType<string>()),
            StatusKind.Done => Loc.T("Upload.Status.Done"),
            _ => string.Empty,
        };
        if (text.Length == 0)
        {
            return text;
        }

        var problems = new[]
        {
            s.WithoutStatistics > 0 ? Loc.P("Upload.Status.WithoutStatistics", s.WithoutStatistics) : null,
            s.Refused > 0 ? Loc.P("Upload.Status.Refused", s.Refused) : null,
            s.NotSent > 0 ? Loc.P("Upload.Status.NotSent", s.NotSent) : null,
            s.Parked > 0 ? Loc.P("Upload.Status.Parked", s.Parked) : null,
        }.OfType<string>().ToList();
        return problems.Count == 0 ? text : text + " " + Loc.F("Upload.Status.SeeLog", string.Join(", ", problems));
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private void SetStatus(StatusKind kind)
    {
        var state = new StatusState(kind, _queue.PendingCount, Backfilling, _withoutStatistics, _refused, _notSent, _queue.ParkedCount, _queue.DroppedCount, BackfillProgress, _halt);
        if (state != _state)
        {
            _state = state;
            StatusChanged?.Invoke();
        }
    }

    private enum StatusKind
    {
        None,
        Waiting,
        Retrying,
        Halted,
        Done,
    }

    private sealed record StatusState(StatusKind Kind, int Pending, bool Backfilling, int WithoutStatistics, int Refused, int NotSent, int Parked, int Dropped,
        (int Done, int Total)? Progress, string? Halt);

    private async Task LoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TimeSpan wait;
            try
            {
                wait = await PassAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                Diag.Error("profile upload: send pass failed", ex);
                wait = Backoff("ERROR_" + ex.GetType().Name);
            }

            try
            {
                await _wake.WaitAsync(wait, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    public void Dispose()
    {
        // Not disposed: the loop may still be registering on its token while it winds down.
        _stop.Cancel();
    }
}
