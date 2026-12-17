using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Match;
#else
namespace Hearthpulse.UI.Main.Match;
#endif

/// <summary>How a game's profile marker is coloured: sent (Positive), a problem to look at (InfoCaution), rejected (Negative), or quiet (Muted).</summary>
public enum ProfileTone
{
    Quiet,
    Ok,
    Caution,
    Bad,
}

/// <summary>
/// The per-game marker of the hearthpulse.net profile in History and on the match page (docs/profile-upload.md
/// "Visibility"): an account glyph, its tone and a tooltip that says where the game stands and why. Not the replay's
/// cloud button: that one is the replay upload.
/// </summary>
public sealed record ProfileMarker(string Glyph, ProfileTone Tone, string Tip) : IImmutableView
{
    /// <summary>mdi-account-check-outline, -clock-outline, -alert-outline, -off-outline.</summary>
    private const string Sent = "\U000F0BE2";
    private const string Waiting = "\U000F0B57";
    private const string Problem = "\U000F0B50";
    private const string NotSent = "\U000F0BE7";

    public bool IsOk => Tone == ProfileTone.Ok;

    public bool IsCaution => Tone == ProfileTone.Caution;

    public bool IsBad => Tone == ProfileTone.Bad;

    public bool IsQuiet => Tone == ProfileTone.Quiet;

    /// <summary>
    /// The marker of <paramref name="sync"/>; null (no marker) while the player is not sending: signed out or sending
    /// off, unless the game already reached the profile.
    /// </summary>
    public static ProfileMarker? Of(ProfileGameSync? sync, bool sending)
    {
        if (sync is null)
        {
            return null;
        }

        var code = sync.Code ?? "?";
        return sync.State switch
        {
            ProfileGameState.Sent => new(Sent, ProfileTone.Ok, Loc.T("Upload.Game.Sent")),
            ProfileGameState.SentWithoutStatistics => new(Sent, ProfileTone.Caution, Loc.F("Upload.Game.SentWithoutStatistics", code)),
            ProfileGameState.Refused => new(Problem, ProfileTone.Bad, Loc.F("Upload.Game.Refused", code)),
            // Signed out or sending off (ProfileGameState.Off, SignedOut): no marker on every card.
            _ when !sending => null,
            ProfileGameState.Queued => new(Waiting, ProfileTone.Quiet, Loc.T("Upload.Game.Queued")),
            ProfileGameState.Paused => new(Waiting, ProfileTone.Caution, Loc.T("Upload.Game.Paused")),
            ProfileGameState.Parked => new(Problem, ProfileTone.Caution, Loc.F("Upload.Game.Parked", code)),
            ProfileGameState.Skipped => new(NotSent, ProfileTone.Quiet, Loc.F("Upload.Game.Skipped", SkipText(code))),
            _ => new(NotSent, ProfileTone.Quiet, Loc.T("Upload.Game.NotYet")),
        };
    }

    /// <summary>Why a game is not sent, in words: "imported from another tracker", "a field the site would not read (rank)".</summary>
    internal static string SkipText(string code) => code.StartsWith("INVALID:", StringComparison.Ordinal)
        ? Loc.F("Upload.Skip.INVALID", code["INVALID:".Length..])
        : Loc.Or("Upload.Skip." + code, code);
}
