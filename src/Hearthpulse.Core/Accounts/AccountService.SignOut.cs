namespace Hearthpulse.Core.Accounts;

public sealed partial class AccountService
{
    /// <summary>
    /// Signs out: the session is gone from memory at once (nothing hands out its tokens any more), then the refresh token
    /// is revoked on the site (<c>oauth/revoke</c>, bounded wait). Local cleanup also works offline. A warning
    /// distinguishes a deferred deletion from a failure that requires another attempt.
    /// </summary>
    public async Task<AccountError?> SignOutAsync(CancellationToken cancellationToken = default)
    {
        string? refresh;
        string? saved;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            refresh = _refreshToken;
            saved = _savedToken;
            LastCheckError = null;
            Forget(keepStore: true);
        }
        finally
        {
            _gate.Release();
        }

        AccountError? warning;
        try
        {
            Activity.ClearFailure(SiteService.Account);
            if (refresh is not null)
            {
                using var wait = new CancellationTokenSource(RevokeWait);
                await TryRevokeAsync(refresh, wait.Token).ConfigureAwait(false);
            }
        }
        finally
        {
            warning = await FinishLocalSignOutAsync(saved).ConfigureAwait(false);
        }

        return warning;
    }

    /// <summary>Retry only the failed local deletion. A retry never revokes or signs out a new session.</summary>
    public Task<AccountError?> RetrySignOutAsync() =>
        LastCheckError?.Code == "SIGN_OUT_FAILED" && _savedToken is { } saved
            ? FinishLocalSignOutAsync(saved)
            : Task.FromResult<AccountError?>(null);

    private async Task<AccountError?> FinishLocalSignOutAsync(string? saved)
    {
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            // Another sign-in can finish during the request. Never clean up that session on an older sign-out.
            if (_refreshToken is not null || saved != _savedToken)
            {
                return null;
            }

            // A scanner can hold the file for a while. Do the bounded retries off the UI thread.
            var result = await Task.Run(DeleteSavedSession, CancellationToken.None).ConfigureAwait(false);
            return ReportLocalCleanup(result);
        }
        finally
        {
            _gate.Release();
        }
    }

    // A sign-in that reached /me has already saved its pending credential. Its rollback can also
    // finish a previous local sign-out, or leave its own credential on disk when both writes fail.
    private AccountError? ReportLocalCleanup(TokenStore.Removal result)
    {
        var warning = result switch
        {
            TokenStore.Removal.Failed => Describe("SIGN_OUT_FAILED"),
            TokenStore.Removal.Deferred => Describe("SIGN_OUT_DEFERRED"),
            _ => null,
        };
        if (result == TokenStore.Removal.Failed || LastCheckError?.Code == "SIGN_OUT_FAILED")
        {
            LastCheckError = result == TokenStore.Removal.Failed ? warning : null;
            Changed?.Invoke();
        }

        return warning;
    }
}
