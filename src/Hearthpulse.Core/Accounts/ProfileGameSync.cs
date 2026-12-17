namespace Hearthpulse.Core.Accounts;

/// <summary>Where one game of the history stands with the hearthpulse.net profile (the marker in History).</summary>
public enum ProfileGameState
{
    /// <summary>Not sent yet: sending is on and the game qualifies, but this device has no record of it ("Send past games").</summary>
    NotYet,

    /// <summary>The site accepted it.</summary>
    Sent,

    /// <summary>The site stored it but left it out of the statistics.</summary>
    SentWithoutStatistics,

    /// <summary>Waiting in the queue.</summary>
    Queued,

    /// <summary>Waiting in the queue while sending is paused or stopped.</summary>
    Paused,

    /// <summary>The site refused it on its own; kept until "Retry".</summary>
    Parked,

    /// <summary>The site rejected it for good.</summary>
    Refused,

    /// <summary>Never sent: not a game the profile keeps (<see cref="ProfileGameSync.Code"/> says why).</summary>
    Skipped,

    /// <summary>Sending games is off.</summary>
    Off,

    /// <summary>Not signed in.</summary>
    SignedOut,
}

/// <summary>
/// A game's <see cref="ProfileGameState"/> and its code: the site's code (rejection, warning, refusal, stop) or, for
/// <see cref="ProfileGameState.Skipped"/>, <see cref="ProfileEvents.SkipReason"/> ("MODE", "IMPORTED"...) or
/// "INVALID:field".
/// </summary>
public sealed record ProfileGameSync(ProfileGameState State, string? Code);
