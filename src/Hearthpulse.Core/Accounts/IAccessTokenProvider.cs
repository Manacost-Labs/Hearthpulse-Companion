namespace Hearthpulse.Core.Accounts;

/// <summary>
/// Access tokens for calls to the site's API (uploaders, the usage gate, replays). <see cref="AccountService"/> is the
/// one implementation: refreshes are single-flight (one at a time, every caller waits for the one under way), so a
/// caller never presents a token a refresh is rotating away and never starts a second refresh with the same token.
/// </summary>
/// <remarks>
/// Use: <c>var token = await provider.GetValidAccessTokenAsync(ct)</c>; null means "not signed in now" (signed out,
/// offline, or the site ended the sign-in). On a 401 from the site call <see cref="ForceRefreshAsync"/> once with the
/// rejected token and retry the request once with what it returns; a second 401 is a real failure.
/// </remarks>
public interface IAccessTokenProvider
{
    /// <summary>A token with more than a minute left, after any refresh under way; renews it when needed.</summary>
    Task<string?> GetValidAccessTokenAsync(CancellationToken cancellationToken = default);

    /// <summary>The site rejected <paramref name="rejected"/>: renew once (shared with any refresh under way) and return the new token.</summary>
    Task<string?> ForceRefreshAsync(string? rejected, CancellationToken cancellationToken = default);
}
