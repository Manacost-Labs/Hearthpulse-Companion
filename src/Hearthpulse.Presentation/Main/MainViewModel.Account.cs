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
    private AccountService? _account;
    private RelayCommand? _signIn;
    private RelayCommand? _cancelSignIn;
    private RelayCommand? _openSignInPage;
    private RelayCommand? _signOut;
    private RelayCommand? _retrySignOut;
    private RelayCommand? _openAccountProfile;
    private RelayCommand? _openAccountSubscription;
    private CancellationTokenSource? _signInCancel;
    private DeviceCode? _accountCode;
    private bool _accountBrowserOpened;
    private bool _accountWaiting;
    private bool _accountCodeExpired;
    private Timer? _accountCodeTick;
    private Func<string> _accountMessage = () => string.Empty;

    /// <summary>Connects the Settings page to the account service; the host restores a saved session afterwards.</summary>
    public void AttachAccount(AccountService account)
    {
        _account = account;
        account.Changed += () => DispatchToUi(RaiseAccount);
        AttachAccountCenter(account);
        RaiseAccount();
    }

    public bool AccountSignedIn => _account?.User is not null;

    public bool CanRetryAccountCleanup => AccountSignedOut && _account?.LastCheckError?.Code == "SIGN_OUT_FAILED";

    /// <summary>Neither signed in nor waiting for the browser (nor showing a code that ran out): the card offers the sign-in button.</summary>
    public bool AccountSignedOut => !AccountSignedIn && !AccountWaiting && !AccountCodeExpired;

    /// <summary>The profile part of the card; hidden while a new sign-in runs or its code ran out.</summary>
    public bool AccountShowProfile => AccountSignedIn && !AccountWaiting && !AccountCodeExpired;

    /// <summary>The sign-in part of the card: getting a code, the code with its countdown, or the code that ran out.</summary>
    public bool AccountCodePanel => AccountWaiting || AccountCodeExpired;

    /// <summary>
    /// The code ran out before the player confirmed it: the card keeps it greyed out with "Get a new code" and "Cancel"
    /// instead of silently going back to the sign-in button.
    /// </summary>
    public bool AccountCodeExpired
    {
        get => _accountCodeExpired;
        private set
        {
            if (Set(ref _accountCodeExpired, value))
            {
                Raise(nameof(AccountSignedOut));
                Raise(nameof(CanRetryAccountCleanup));
                Raise(nameof(AccountMessage));
                Raise(nameof(AccountShowProfile));
                Raise(nameof(AccountCodePanel));
                Raise(nameof(AccountCodeLive));
                Raise(nameof(AccountCodeCountdown));
            }
        }
    }

    /// <summary>A code the player can still confirm is on the card (its copy and reopen buttons show).</summary>
    public bool AccountCodeLive => AccountHasCode && !AccountCodeExpired;

    /// <summary>"The code is valid for 9:59", ticking every second; "The code has expired" once it ran out.</summary>
    public string AccountCodeCountdown => _accountCode is not { } code
        ? string.Empty
        : AccountCodeExpired || code.Expired(AccountNow())
            ? Loc.T("Main.Account.CodeExpired")
            : Loc.F("Main.Account.CodeExpiresIn", DeviceCode.Countdown(code.Remaining(AccountNow())));

    /// <summary>The avatar's letters from <c>/me</c> (the site has no picture); empty in streamer mode, which hides the avatar.</summary>
    public string AccountAvatarInitials => !StreamerMode && _account?.User?.AvatarInitials is { Length: > 0 } letters ? letters : string.Empty;

    public bool AccountHasAvatar => AccountAvatarInitials.Length > 0;

    /// <summary>"Signed in until 22 Nov 2026"; close to the end, a nudge to sign in again (see <see cref="AccountService.SessionNote"/>).</summary>
    public string AccountSessionNote => _account?.SessionNote ?? string.Empty;

    /// <summary>
    /// The sign-in ends within three days (or has ended): the card shows the banner with "Renew sign-in", which starts a
    /// new device flow (<see cref="SignIn"/>).
    /// </summary>
    public bool AccountSessionEndingSoon => _account?.SessionEndingSoon == true;

    /// <summary>The usual "signed in until" line, shown when no banner is.</summary>
    public bool AccountSessionNoteQuiet => AccountSessionNote.Length > 0 && !AccountSessionEndingSoon;

    /// <summary>The site account's name; in streamer mode only "Signed in" (the name stays off the stream).</summary>
    public string AccountName => _account?.User?.DisplayName is { Length: > 0 } name
        ? StreamerMode ? Loc.T("Stream.Mode.AccountHidden") : name
        : string.Empty;

    /// <summary>Paid access in one line ("Boosty subscription: Arena, Battlegrounds").</summary>
    public string AccountSubscription => _account?.Entitlements.Summary ?? string.Empty;

    public bool AccountHasSubscription => _account?.Entitlements.HasAccess == true;

    /// <summary>A sign-in is under way (getting a code, or waiting for the player to confirm it).</summary>
    public bool AccountWaiting
    {
        get => _accountWaiting;
        private set
        {
            if (Set(ref _accountWaiting, value))
            {
                Raise(nameof(AccountSignedOut));
                Raise(nameof(CanRetryAccountCleanup));
                Raise(nameof(AccountMessage));
                Raise(nameof(AccountShowProfile));
                Raise(nameof(AccountCodePanel));
            }
        }
    }

    /// <summary>The code to type on the site has arrived.</summary>
    public bool AccountHasCode => _accountCode is not null;

    public string AccountUserCode => _accountCode?.UserCode ?? string.Empty;

    /// <summary>Where to type the code: "hearthpulse.net/connect".</summary>
    public string AccountCodeUri => _accountCode?.DisplayUri ?? string.Empty;

    /// <summary>Under the code: whether the browser has the page open or the player has to open it.</summary>
    public string AccountWaitingHint => _accountBrowserOpened
        ? Loc.T("Main.Account.WaitingOpened")
        : Loc.T("Main.Account.WaitingOpen");

    /// <summary>The last error (or confirmation) under the card; kept as a text maker so it follows a language change.</summary>
    public string AccountMessage => CanRetryAccountCleanup ? Loc.T("Core.Account.Error.SignOutFailed") : _accountMessage();

    private void ShowAccountMessage(Func<string> text)
    {
        _accountMessage = text;
        Raise(nameof(AccountMessage));
    }

    /// <summary>Gets a code from hearthpulse.net, opens the confirmation page and waits for the player.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD101:Avoid unsupported async delegates", Justification = "RelayCommand takes an Action in both UIs. Kept on purpose (Q7, 2026-11-02): the account service reports failures as results. Cancel included: SignInAsync catches the OperationCanceledException of its own token and returns CANCELLED (shown as the message), AccountClient turns an HTTP timeout into OFFLINE, and the poll that may bring tokens runs uncancelled (AccountSignInCancelTests). Anything else that escapes still reaches the dispatcher's crash window instead of only the log.")]
    public RelayCommand SignIn => _signIn ??= new RelayCommand(async () =>
    {
        if (_account is null || AccountWaiting)
        {
            return;
        }

        ShowAccountMessage(() => string.Empty);
        ShowAccountCode(null, opened: false);
        AccountCodeExpired = false;
        AccountWaiting = true;
        using var cancel = new CancellationTokenSource();
        _signInCancel = cancel;
        AccountError? error = null;
        try
        {
            error = await _account.SignInAsync((code, opened) => DispatchToUi(() => ShowAccountCode(code, opened)), cancel.Token);
            var message = error?.Message ?? string.Empty;
            ShowAccountMessage(() => message);
        }
        finally
        {
            _signInCancel = null;
            // A code that ran out stays on the card, greyed out, with "Get a new code"; anything else clears it.
            var expired = error?.Code == "EXPIRED_TOKEN" && _accountCode is not null;
            if (!expired)
            {
                ShowAccountCode(null, opened: false);
            }

            AccountCodeExpired = expired;
            StopCodeTick();
            AccountWaiting = false;
        }
    });

    /// <summary>Cancel on the card: stops the waiting, or puts away a code that ran out.</summary>
    public RelayCommand CancelSignIn => _cancelSignIn ??= new RelayCommand(() =>
    {
        if (_signInCancel is { } waiting)
        {
            waiting.Cancel();
        }
        else if (AccountCodeExpired)
        {
            ShowAccountCode(null, opened: false);
            AccountCodeExpired = false;
            ShowAccountMessage(() => string.Empty);
        }
    });

    public RelayCommand OpenSignInPage => _openSignInPage ??= new RelayCommand(() =>
    {
        if (_accountCode is not null && _account?.OpenSignInPage(_accountCode) == false)
        {
            var uri = AccountCodeUri;
            ShowAccountMessage(() => Loc.F("Main.Account.OpenFailedAt", uri));
        }
    });

    public RelayCommand SignOut => _signOut ??= SignOutCommand(retry: false);
    public RelayCommand RetrySignOut => _retrySignOut ??= SignOutCommand(retry: true);

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "VSTHRD101:Avoid unsupported async delegates", Justification = "RelayCommand accepts an Action. AccountService returns a result for cleanup failures.")]
    private RelayCommand SignOutCommand(bool retry) => new(async () =>
    {
        if (_account is not { } account || (retry ? !CanRetryAccountCleanup : !AccountShowProfile))
        {
            return;
        }

        var warning = retry ? await account.RetrySignOutAsync() : await account.SignOutAsync();
        if (account == _account && !account.SignedIn)
        {
            Raise(nameof(CanRetryAccountCleanup));
            ShowAccountMessage(() => warning?.Message ?? Loc.T("Main.Account.SignedOut"));
        }
    });

    public RelayCommand OpenAccountProfile => _openAccountProfile ??= new RelayCommand(() =>
    {
        if (_account?.OpenProfile() == false)
        {
            ShowAccountMessage(() => Loc.T("Main.Account.BrowserFailed"));
        }
    });

    /// <summary>The site's plan section: the subscription that lifts the daily free limit of the pool's stats in a game (plan 3.1).</summary>
    public RelayCommand OpenAccountSubscription => _openAccountSubscription ??= new RelayCommand(() =>
    {
        if (_account?.OpenSubscription() == false)
        {
            ShowAccountMessage(() => Loc.T("Main.Account.BrowserFailed"));
        }
    });

    private void ShowAccountCode(DeviceCode? code, bool opened)
    {
        _accountCode = code;
        _accountBrowserOpened = opened;
        Raise(nameof(AccountHasCode));
        Raise(nameof(AccountCodeLive));
        Raise(nameof(AccountUserCode));
        Raise(nameof(AccountCodeUri));
        Raise(nameof(AccountWaitingHint));
        Raise(nameof(AccountCodeCountdown));
        if (code is not null && AccountWaiting)
        {
            StartCodeTick();
        }
        else
        {
            StopCodeTick();
        }
    }

    // The account's clock (tests set it), else the machine's.
    private DateTime AccountNow() => _account?.UtcNow() ?? DateTime.UtcNow;

    /// <summary>The countdown under the code moves once a second while the app waits for the player.</summary>
    private void StartCodeTick()
    {
        _accountCodeTick ??= new Timer(_ => DispatchToUi(() => Raise(nameof(AccountCodeCountdown))), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    private void StopCodeTick()
    {
        _accountCodeTick?.Dispose();
        _accountCodeTick = null;
    }

    private void RaiseAccount()
    {
        Raise(nameof(AccountSignedIn));
        Raise(nameof(AccountSignedOut));
        Raise(nameof(CanRetryAccountCleanup));
        Raise(nameof(AccountMessage));
        Raise(nameof(AccountShowProfile));
        Raise(nameof(AccountSessionNote));
        Raise(nameof(AccountSessionEndingSoon));
        Raise(nameof(AccountSessionNoteQuiet));
        Raise(nameof(AccountName));
        Raise(nameof(AccountAvatarInitials));
        Raise(nameof(AccountHasAvatar));
        Raise(nameof(AccountSubscription));
        Raise(nameof(AccountHasSubscription));
        RaiseAccountCenter();
        RefreshProfileMarkers();
    }
}
