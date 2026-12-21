using System.Globalization;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Core.Accounts;

public sealed partial class AccountService
{
    /// <summary>The refresh under way (a completed task when none): everybody who needs a token waits for it.</summary>
    private Task RefreshInFlight
    {
        get
        {
            lock (_flightGate)
            {
                return _flight is { IsCompleted: false } running ? running : Task.CompletedTask;
            }
        }
    }

    /// <summary>
    /// Single-flight refresh: a caller joins the refresh under way instead of starting another (one that also re-reads
    /// <c>/me</c> covers one that does not; the other way round the profile read runs right after). The refresh itself
    /// is never cancelled: once the site has rotated the token its answer must be stored, even if every caller stopped
    /// waiting. <paramref name="stale"/> is the access token a 401 rejected (<see cref="ForceRefreshAsync"/>).
    /// </summary>
    private Task<AccountError?> RefreshAsync(bool withProfile, CancellationToken cancellationToken, string? stale = null)
    {
        TaskCompletionSource<AccountError?>? mine = null;
        Task<AccountError?>? before = null;
        Task<AccountError?> flight;
        lock (_flightGate)
        {
            if (_flight is { IsCompleted: false } running && (_flightWithProfile || !withProfile))
            {
                flight = running;
            }
            else
            {
                before = _flight is { IsCompleted: false } ? _flight : null;
                mine = new TaskCompletionSource<AccountError?>(TaskCreationOptions.RunContinuationsAsynchronously);
                _flight = flight = mine.Task;
                _flightWithProfile = withProfile;
            }
        }

        if (mine is not null)
        {
            _ = FlyAsync(mine, before, withProfile, stale);
        }

        return flight.WaitAsync(cancellationToken);
    }

    private async Task FlyAsync(TaskCompletionSource<AccountError?> result, Task<AccountError?>? before, bool withProfile, string? stale)
    {
        try
        {
            if (before is not null)
            {
                await ((Task)before).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }

            await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            result.SetResult(await RefreshHeldAsync(withProfile, stale).ConfigureAwait(false));
        }
        catch (Exception ex)
        {
            result.SetException(ex);
        }
    }

    private async Task<AccountError?> RefreshHeldAsync(bool withProfile, string? stale)
    {
        try
        {
            if (_refreshToken is null || User is null)
            {
                return Describe("SIGNED_OUT");
            }

            // Another caller may have renewed the token while this one waited for the gate.
            if (!withProfile && _accessToken is not null && _accessToken != stale && DateTime.UtcNow < _accessExpires - RefreshMargin)
            {
                return null;
            }

            // After a refresh that failed on the wire, background callers wait out a short backoff instead of sending
            // the token again at their own pace; "Check now", the start and the retry while offline go ahead.
            if (!withProfile && _refreshFailures > 0 && UtcNow() < _refreshBlockedUntil)
            {
                return Describe(_refreshFailure ?? "OFFLINE");
            }

            if (_refreshUncertain && !TryAdoptSavedToken())
            {
                // A different sign-in now owns the saved session. Never revoke, overwrite or delete its token.
                LastCheckError = Describe("WRONG_ACCOUNT");
                Forget(keepStore: true);
                return LastCheckError;
            }

            AccountTokens tokens;
            try
            {
                tokens = await client.RefreshAsync(_refreshToken, CancellationToken.None).ConfigureAwait(false);
            }
            catch (AccountException ex) when (!Transient.Contains(ex.Code))
            {
                // Revoked, expired or rotated away: the site will not take this session back. Whoever asked (the start,
                // an uploader, an API call), the card says the sign-in ended instead of quietly showing "signed out".
                Diag.Info($"account: saved session rejected ({ex.Code})");
                Activity.Failed(SiteService.Account, ex.Code);
                LastCheckError = Describe(ex.Code);
                Forget();
                return LastCheckError;
            }
            catch (AccountException ex)
            {
                // The request may have reached the site and rotated the token with the answer lost on the way back.
                // The next try first re-reads the saved token (another instance of the app may hold the new one) and
                // waits a growing pause.
                _refreshUncertain = true;
                _refreshFailure = ex.Code;
                _refreshFailures++;
                var pause = TimeSpan.FromTicks(FirstRefreshRetry.Ticks << Math.Min(_refreshFailures - 1, 5));
                _refreshBlockedUntil = UtcNow() + (pause > MaxRefreshRetry ? MaxRefreshRetry : pause);
                Diag.Info($"account: refresh failed ({ex.Code}), next try not before {_refreshBlockedUntil:HH:mm:ss}");
                throw;
            }


            // The old refresh token is dead from here on: store the new pair before anything else uses the access token.
            Accept(tokens, User, profileUrl: null);
            if (!withProfile)
            {
                return null;
            }

            try
            {
                var (user, profileUrl) = await client.GetMeAsync(tokens.AccessToken, CancellationToken.None).ConfigureAwait(false);
                if (User.Id.Length > 0 && user.Id != User.Id)
                {
                    throw new AccountException("WRONG_ACCOUNT", "refreshed session belongs to another account");
                }

                Accept(tokens, user, profileUrl);
            }
            catch (AccountException ex) when (Transient.Contains(ex.Code))
            {
                Diag.Info($"account: profile not refreshed ({ex.Code})");
                Activity.Failed(SiteService.Account, ex.Code);
            }
            catch (AccountException ex)
            {
                // The new pair refreshes but is not good for the profile: give it back instead of leaving it alive.
                Diag.Info($"account: session dropped after /me ({ex.Code})");
                Activity.Failed(SiteService.Account, ex.Code);
                LastCheckError = Describe(ex.Code);
                var refresh = _refreshToken;
                Forget();
                if (refresh is not null)
                {
                    await TryRevokeAsync(refresh).ConfigureAwait(false);
                }

                return Describe(ex.Code);
            }

            return null;
        }
        catch (AccountException ex)
        {
            Activity.Failed(SiteService.Account, ex.Code);
            return Describe(ex.Code);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task TryRevokeAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        try
        {
            await client.RevokeAsync(refreshToken, cancellationToken).ConfigureAwait(false);
        }
        catch (AccountException ex)
        {
            Diag.Info($"account: could not revoke the session ({ex.Code})");
        }
        catch (OperationCanceledException)
        {
            Diag.Info("account: the site did not answer the revoke in time");
        }
    }

    /// <summary>
    /// Before a refresh that follows one lost on the wire: when the saved session holds a refresh token this process did
    /// not write (another instance of the app refreshed meanwhile), that one is the live token and is used instead of
    /// presenting the old one again. Call under the gate.
    /// </summary>
    private bool TryAdoptSavedToken()
    {
        if (_store.Read(client.Site, dropIncompatible: false) is not { } saved || saved.RefreshToken == _refreshToken || saved.RefreshToken == _savedToken)
        {
            return true;
        }

        if (User is not { Id.Length: > 0 } user || saved.User.Id != user.Id)
        {
            return false;
        }

        Diag.Info("account: the same account has a newer saved refresh token, using it");
        _refreshToken = saved.RefreshToken;
        _savedToken = saved.RefreshToken;
        return true;
    }

    /// <summary>Writes the session and remembers which refresh token is on disk. Call under the gate.</summary>
    private void SaveSession(string refreshToken, AccountUser user, DateTime? expires, bool newSignIn = false)
    {
        // Only a new sign-in explicitly replaces a previous session. Both the token response and the later /me
        // response must still own the file to publish refreshed credentials to callers.
        var result = newSignIn
            ? _store.Save(refreshToken, user, expires, client.Site) ? TokenStore.WriteResult.Stored : TokenStore.WriteResult.Failed
            : _store.Replace(_savedToken, refreshToken, user, expires, client.Site);
        if (result == TokenStore.WriteResult.Superseded)
        {
            LastCheckError = Describe("WRONG_ACCOUNT");
            Forget(keepStore: true);
            throw new AccountException("WRONG_ACCOUNT", "saved session changed during the request");
        }

        if (result == TokenStore.WriteResult.Stored)
        {
            _savedToken = refreshToken;
        }
        else
        {
            Diag.Error("account: refresh token kept in memory only");
        }
    }

    private TokenStore.Removal DeleteSavedSession()
    {
        var result = _savedToken is { } saved ? _store.DeleteIfCurrent(saved, client.Site) : TokenStore.Removal.Done;
        if (result != TokenStore.Removal.Failed)
        {
            _savedToken = null;
        }

        return result;
    }

    /// <summary>Takes new tokens; a rotated refresh token replaces the stored one at once. Call under the gate.</summary>
    private void Accept(AccountTokens tokens, AccountUser user, Uri? profileUrl, DateTime? sessionExpires = null)
    {
        // Disk first: GetAccessTokenAsync hands out a valid access token without taking the gate, so the new pair
        // must be stored before that token becomes visible.
        var refresh = tokens.RefreshToken ?? _refreshToken;
        var expires = sessionExpires ?? SessionExpires;
        if (refresh is not null)
        {
            SaveSession(refresh, user, expires);
        }

        _refreshToken = refresh;
        _refreshUncertain = false;
        _refreshFailures = 0;
        _refreshFailure = null;
        User = user;
        ProfileUrl = profileUrl ?? ProfileUrl;
        SessionExpires = expires;
        _accessExpires = DateTime.UtcNow.AddSeconds(tokens.ExpiresIn);
        Volatile.Write(ref _accessToken, tokens.AccessToken);
        SetSession(user, newSignIn: sessionExpires is not null);
        Activity.Succeeded(SiteService.Account);

        WatchSessionEnd();
        Changed?.Invoke();
    }

    /// <summary>
    /// Drops the session here; <paramref name="keepStore"/> leaves the saved file for sign-out to delete after its
    /// revoke. Call under the gate.
    /// </summary>
    private void Forget(bool keepStore = false)
    {
        Volatile.Write(ref _session, null);
        _accessToken = null;
        _refreshToken = null;
        SessionExpires = null;
        _phaseTimer?.Dispose();
        _phaseTimer = null;
        var had = User is not null;
        User = null;
        _refreshUncertain = false;
        _refreshFailures = 0;
        _refreshFailure = null;
        if (!keepStore)
        {
            DeleteSavedSession();
        }

        UpdateRetry();
        if (had)
        {
            Changed?.Invoke();
        }
    }

    // Called with the token gate held (or while restoring before any token is available).
    private void SetSession(AccountUser user, bool newSignIn)
    {
        // From the first sign-in on, every change of the journal re-checks whether the retry while offline is due.
        if (Interlocked.Exchange(ref _watching, 1) == 0)
        {
            Activity.Changed += UpdateRetry;
        }

        if (user.Id.Length == 0)
        {
            Volatile.Write(ref _session, null);
            return;
        }

        if (newSignIn || Session?.AccountId != user.Id)
        {
            Volatile.Write(ref _session, new AccountSession(user.Id, Interlocked.Increment(ref _sessionGeneration)));
        }

        // The journal's game counters belong to this account: another one signing in starts them over.
        Activity.BindAccount(user.Id);
    }

    /// <summary>
    /// Starts, keeps or stops the retry while offline: signed in and <see cref="AccountLink.Offline"/> schedules a light
    /// <c>/me</c> on the backoff (one at a time); any other state cancels it and starts the backoff over.
    /// </summary>
    private void UpdateRetry()
    {
        var now = Time.GetUtcNow().UtcDateTime;
        var offline = SignedIn && AccountConnection.Of(this, now).Link == AccountLink.Offline;
        lock (_retryGate)
        {
            if (!offline)
            {
                _retryTimer?.Dispose();
                _retryTimer = null;
                _retryFailures = 0;
                _nextTry = null;
                return;
            }

            if (_retryTimer is not null || _retrying)
            {
                return;
            }

            var wait = TimeSpan.FromTicks(FirstOfflineRetry.Ticks << Math.Min(_retryFailures, 4));
            wait = wait > MaxOfflineRetry ? MaxOfflineRetry : wait;
            _nextTry = now + wait;
            _retryTimer = Time.CreateTimer(_ => StartRetry(), null, wait, Timeout.InfiniteTimeSpan);
        }
    }

    private void StartRetry()
    {
        lock (_retryGate)
        {
            _retryTimer?.Dispose();
            _retryTimer = null;
            if (_retrying)
            {
                return;
            }

            _retrying = true;
            _retryFailures++;
        }

        PendingRetry = RetryAsync();
    }

    private async Task RetryAsync()
    {
        try
        {
            if (_refreshToken is not null && User is not null)
            {
                Diag.Info("account: no connection, asking the site again");
                LastCheckError = await RefreshAsync(withProfile: true, CancellationToken.None).ConfigureAwait(false);
            }
        }
        finally
        {
            lock (_retryGate)
            {
                _retrying = false;
            }

            UpdateRetry();
        }
    }

    private void WatchSessionEnd()
    {
        _phase = Phase();
        _phaseTimer ??= new Timer(_ => CheckSessionPhase(), null, PhaseCheck, PhaseCheck);
    }

    // 0 = fine, 1 = ending within three days, 2 = ended.
    private int Phase() => SessionExpires is not { } end ? 0 : UtcNow() >= end ? 2 : SessionEndingSoon ? 1 : 0;
}
