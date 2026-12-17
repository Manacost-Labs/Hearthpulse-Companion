#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

public sealed partial class MainViewModel
{
    private ProfileUploader? _uploader;
    private RelayCommand? _uploadPastGames;
    private RelayCommand? _openPrivacy;
    private RelayCommand? _openTrackerData;
    private RelayCommand? _acceptUploadConsent;
    private RelayCommand? _declineUploadConsent;
    private Func<string> _uploadMessage = () => string.Empty;

    /// <summary>Raised when the player turns sending games to the profile on or off; the host saves the settings.</summary>
    public event Action? UploadSettingChanged;

    /// <summary>Connects the account card's "Send games to my profile" switch and status to the uploader.</summary>
    public void AttachUploader(ProfileUploader uploader)
    {
        _uploader = uploader;
        uploader.StatusChanged += () => DispatchToUi(() =>
        {
            Raise(nameof(UploadStatus));
            RaiseAccountCenter();
            RefreshProfileMarkers();
        });
        Raise(nameof(UploadStatus));
    }

    /// <summary>
    /// Send finished games to the hearthpulse.net profile (<see cref="Core.AppSettings.UploadGamesToProfile"/>): off until
    /// the player agrees (<see cref="UploadConsentAsking"/> or this switch). Turning it off while games wait asks first
    /// (<see cref="UploadOffConfirmText"/>): those games would not be sent.
    /// </summary>
    public bool UploadGames
    {
        get => Settings.UploadGamesToProfile;
        set
        {
            if (Settings.UploadGamesToProfile == value)
            {
                return;
            }

            // The switch is an answer too: the question card does not come back.
            SetUploadAsked();

            if (!value && _uploader?.PendingCount is int pending && pending > 0)
            {
                // The switch stays on until the player answers the question under it.
                SetUploadOffPending(pending);
                Raise();
                return;
            }

            ApplyUploadGames(value);
        }
    }

    private void ApplyUploadGames(bool value)
    {
        Settings.UploadGamesToProfile = value;
        if (!value)
        {
            // Sending is off: its last failure is no longer news and must not keep the connection at "no connection".
            _account?.Activity.ClearFailure(SiteService.Games);
        }

        SetUploadOffPending(0);
        Raise(nameof(UploadGames));
        Raise(nameof(UploadStatus));
        RaiseAccountCenter();
        ShowUploadMessage(() => string.Empty);
        UploadSettingChanged?.Invoke();
        _uploader?.Kick();
        RefreshProfileMarkers();
    }

    /// <summary>
    /// The one question after the first sign-in (legal L-M1, opt-in): send games to the profile? Shown in Settings →
    /// Account while signed in and not answered yet (<see cref="Core.AppSettings.ProfileUploadAsked"/>).
    /// </summary>
    public bool UploadConsentAsking => AccountShowProfile && !Settings.ProfileUploadAsked;

    /// <summary>"Send games": sending goes on and the question is answered.</summary>
    public RelayCommand AcceptUploadConsent => _acceptUploadConsent ??= new RelayCommand(() =>
    {
        SetUploadAsked();
        if (UploadGames)
        {
            UploadSettingChanged?.Invoke();
        }
        else
        {
            ApplyUploadGames(true);
        }
    });

    /// <summary>"Not now": sending stays off and the question is answered; the switch turns it on later.</summary>
    public RelayCommand DeclineUploadConsent => _declineUploadConsent ??= new RelayCommand(() =>
    {
        SetUploadAsked();
        UploadSettingChanged?.Invoke();
    });

    private void SetUploadAsked()
    {
        if (!Settings.ProfileUploadAsked)
        {
            Settings.ProfileUploadAsked = true;
            Raise(nameof(UploadConsentAsking));
        }
    }

    /// <summary>The site's privacy policy.</summary>
    public RelayCommand OpenPrivacy => _openPrivacy ??= new RelayCommand(() =>
    {
        if (_account?.OpenPrivacy() == false)
        {
            var url = _account.PrivacyUrl.AbsoluteUri;
            ShowUploadMessage(() => Loc.F("Upload.Message.PrivacyFailed", url));
        }
    });

    /// <summary>"App data" on the account page: export or delete what the tracker sent.</summary>
    public RelayCommand OpenTrackerData => _openTrackerData ??= new RelayCommand(() =>
    {
        if (_account?.OpenTrackerData() == false)
        {
            var url = _account.TrackerDataUrl.AbsoluteUri;
            ShowUploadMessage(() => Loc.F("Upload.Message.DataFailed", url));
        }
    });

    /// <summary>Queued games, or why sending waits; empty when there is nothing to say.</summary>
    public string UploadStatus => UploadGames ? _uploader?.Status ?? string.Empty : string.Empty;

    /// <summary>The answer to the "Send past games" button or a link that did not open, in the interface language.</summary>
    public string UploadMessage => _uploadMessage();

    private void ShowUploadMessage(Func<string> text)
    {
        _uploadMessage = text;
        Raise(nameof(UploadMessage));
    }

    /// <summary>
    /// Sends every past game of the history that is not on the profile yet. The uploader reads the history a page at a
    /// time; the status line beside the button counts what still waits.
    /// </summary>
    public RelayCommand UploadPastGames => _uploadPastGames ??= new RelayCommand(() =>
    {
        if (_uploader is null)
        {
            return;
        }

        var key = !UploadGames
            ? "Upload.Message.TurnOnFirst"
            : _uploader.StartBackfill()
                ? "Upload.Message.BackfillStarted"
                : "Upload.Message.SignInFirst";
        ShowUploadMessage(() => Loc.T(key));
    });
}
