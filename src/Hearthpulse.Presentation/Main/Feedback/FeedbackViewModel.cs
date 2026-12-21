using Hearthpulse.Core;
using Hearthpulse.Core.Accounts;
using Hearthpulse.Core.Diagnostics;
using Hearthpulse.Core.Localization;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Infrastructure;
#else
using Hearthpulse.UI.Infrastructure;
#endif

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main.Feedback;
#else
namespace Hearthpulse.UI.Main.Feedback;
#endif

/// <summary>
/// The feedback dialog (docs/report-a-problem.md, "Feedback"): the kind, the text, an optional contact and "Attach
/// technical data", then one send per press of "Send". Nothing leaves the machine before that. A failed send keeps
/// the text and offers the diagnostics archive and GitHub's form instead. The main window's model keeps one for the
/// whole run, so a closed dialog opens again with its text and with what a send did meanwhile; all of it in memory only.
/// </summary>
public sealed class FeedbackViewModel : Observable
{
    /// <summary>The count of characters left shows once this few remain.</summary>
    private const int RemainingFrom = 200;

    private readonly string _dataFolder;
    private readonly string _version;
    private readonly string _ui;
    private readonly Func<FeedbackMessage, Task<FeedbackOutcome>> _send;
    private FeedbackKind _kind;
    private string _message = string.Empty;
    private string _contact = string.Empty;
    private bool _attach = true;
    private (string Id, FeedbackKind Kind, string Message, string Contact, bool Attach)? _tried;
    private FeedbackOutcome? _failure;
    private bool _sending;
    private bool _sent;
    private bool _browserFailed;
    private RelayCommand? _sendCommand;
    private RelayCommand? _writeAnother;
    private RelayCommand? _openIssueForm;

    /// <param name="dataFolder">Hearthpulse's data folder: its log's tail goes with "Attach technical data".</param>
    /// <param name="version">The app's version.</param>
    /// <param name="send">Sends a built message to the site.</param>
    public FeedbackViewModel(string dataFolder, string version, Func<FeedbackMessage, Task<FeedbackOutcome>> send)
    {
        _dataFolder = dataFolder;
        _version = version;
        _send = send;
#if HEARTHPULSE_WPF
        _ui = "wpf";
#else
        _ui = "avalonia";
#endif
        Loc.Instance.LanguageChanged += OnLanguageChanged;
    }

    /// <summary>The page that was open when the dialog was (a <c>MainViewModel.NavPages</c> name); goes with the technical data.</summary>
    public string? Page { get; set; }

    public bool IsBug { get => _kind == FeedbackKind.Bug; set => Choose(FeedbackKind.Bug, value); }

    public bool IsData { get => _kind == FeedbackKind.Data; set => Choose(FeedbackKind.Data, value); }

    public bool IsIdea { get => _kind == FeedbackKind.Idea; set => Choose(FeedbackKind.Idea, value); }

    /// <summary>The player's text; required.</summary>
    public string Message
    {
        get => _message;
        set
        {
            if (Set(ref _message, value ?? string.Empty))
            {
                Raise(nameof(CanSend));
                Raise(nameof(SendTip));
                Raise(nameof(Remaining));
            }
        }
    }

    /// <summary>An example of a message of the chosen kind, shown while the box is empty.</summary>
    public string MessageHint => Loc.T(_kind switch
    {
        FeedbackKind.Data => "Feedback.Hint.Data",
        FeedbackKind.Idea => "Feedback.Hint.Idea",
        _ => "Feedback.Hint.Bug",
    });

    /// <summary>"Осталось 120 знаков" near the site's limit; empty before that.</summary>
    public string Remaining => FeedbackMessage.MaxMessage - _message.Length is <= RemainingFrom and var left
        ? Loc.P("Feedback.Remaining", Math.Max(0, left))
        : string.Empty;

    /// <summary>Where to answer: an e-mail, Discord or Telegram name. Optional.</summary>
    public string Contact { get => _contact; set => Set(ref _contact, value ?? string.Empty); }

    /// <summary>The open page and the log's tail go too (on until the player turns it off).</summary>
    public bool AttachDiagnostics { get => _attach; set => Set(ref _attach, value); }

    /// <summary>The form can be changed: nothing is on its way and the thanks for a sent message are not showing.</summary>
    public bool CanEdit => !_sending && !_sent;

    /// <summary>"Send" works: there is a text and nothing is on its way.</summary>
    public bool CanSend => CanEdit && !string.IsNullOrWhiteSpace(_message);

    /// <summary>Why "Send" is off while the form waits for a text; null otherwise.</summary>
    public string? SendTip => CanEdit && !CanSend ? Loc.T("Feedback.SendEmptyTip") : null;

    /// <summary>The message is on its way.</summary>
    public bool IsSending => _sending;

    /// <summary>The site stored the message: the form gives way to the thanks and "Write another".</summary>
    public bool IsSent => _sent;

    /// <summary>The last send failed: the archive and GitHub's form are offered.</summary>
    public bool HasFailed => !_sending && !_sent && _failure is not null;

    /// <summary>What the last send did, in the interface language; empty before the first.</summary>
    public string Status => _browserFailed ? Loc.F("Report.OpenFormFailed", DiagnosticsBundle.IssueFormUrl)
        : _sending ? Loc.T("Feedback.Sending")
        : _sent ? Loc.T("Feedback.Sent")
        : _failure is { } failure ? Loc.T(FailureKey(failure))
        : string.Empty;

    /// <summary>The status line takes the error colour.</summary>
    public bool StatusIsError => _browserFailed || HasFailed;

    public RelayCommand Send => _sendCommand ??= new RelayCommand(() => SendAsync().Forget("Feedback: sending"));

    /// <summary>After a sent message: back to an empty form (the kind and the contact stay).</summary>
    public RelayCommand WriteAnother => _writeAnother ??= new RelayCommand(StartOver);

    /// <summary>Opens GitHub's "new issue" page with the templates (<see cref="DiagnosticsBundle.IssueFormUrl"/>).</summary>
    public RelayCommand OpenIssueForm => _openIssueForm ??= new RelayCommand(() =>
    {
        _browserFailed = !OpenBrowser(new Uri(DiagnosticsBundle.IssueFormUrl));
        RaiseState();
    });

    /// <summary>Where the log is read and cleaned: the pool in the app, the caller in tests (as MainViewModel's).</summary>
    internal BackgroundWork Background { get; set; } = BackgroundWork.Pool;

    /// <summary>The browser call, swapped in tests.</summary>
    internal Func<Uri, bool> OpenBrowser { get; set; } = SystemBrowser.Open;

    /// <summary>The clock for the message's time, swapped in tests.</summary>
    internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

    /// <summary>A new message's id (UUID v4), swapped in tests.</summary>
    internal Func<string> NewId { get; set; } = () => Guid.NewGuid().ToString("D");

    /// <summary>The dialog opens: the thanks for the message sent last time give way to an empty form.</summary>
    public void Reopen()
    {
        if (_sent)
        {
            StartOver();
        }
    }

    /// <summary>
    /// Builds the message (with "Attach technical data": the page and the log's tail, read and cleaned now) and sends it
    /// once. Sent: the text is cleared. Failed: the text stays and the status says what to do. Closing the dialog does
    /// not stop a send that has started.
    /// </summary>
    public async Task SendAsync()
    {
        if (!CanSend)
        {
            return;
        }

        var (kind, text, contact, attach) = (_kind, _message, _contact, _attach);
        // The same content goes again under the id of its first try, so the site stores it once even when only the
        // answer was lost; a changed one is a new message.
        var id = _tried is { } tried && (tried.Kind, tried.Message, tried.Contact, tried.Attach) == (kind, text, contact, attach) ? tried.Id : NewId();
        _tried = (id, kind, text, contact, attach);
        (_failure, _browserFailed, _sending) = (null, false, true);
        RaiseState();
        var outcome = FeedbackOutcome.Failed;
        try
        {
            var (folder, page, ui, version, language, now) = (_dataFolder, Page, _ui, _version, Loc.Instance.Language, UtcNow());
            var message = await Background.RunAsync(() => FeedbackMessage.Build(
                id, kind, text, contact, attach ? page : null, attach ? FeedbackMessage.LogTail(folder) : null, ui, version, language, now));
            outcome = await _send(message);
        }
        finally
        {
            _sending = false;
            if (outcome == FeedbackOutcome.Sent)
            {
                (_tried, _sent, _message) = (null, true, string.Empty);
            }
            else
            {
                _failure = outcome;
            }

            RaiseState();
        }
    }

    /// <summary>Stop following the language (a model made for a test or a render).</summary>
    public void Detach() => Loc.Instance.LanguageChanged -= OnLanguageChanged;

    private void StartOver()
    {
        _sent = false;
        RaiseState();
    }

    private void Choose(FeedbackKind kind, bool chosen)
    {
        // A radio button that lost the choice reports false: the one that took it sets the kind.
        if (!chosen || _kind == kind)
        {
            return;
        }

        _kind = kind;
        Raise(nameof(IsBug));
        Raise(nameof(IsData));
        Raise(nameof(IsIdea));
        Raise(nameof(MessageHint));
    }

    private static string FailureKey(FeedbackOutcome outcome) => outcome switch
    {
        FeedbackOutcome.Offline => "Feedback.Failed.Offline",
        FeedbackOutcome.NotAvailable => "Feedback.Failed.NotAvailable",
        FeedbackOutcome.RateLimited => "Feedback.Failed.RateLimited",
        FeedbackOutcome.TooLarge => "Feedback.Failed.TooLarge",
        FeedbackOutcome.Refused => "Feedback.Failed.Refused",
        _ => "Feedback.Failed.Other",
    };

    private void RaiseState()
    {
        Raise(nameof(Message));
        Raise(nameof(Remaining));
        Raise(nameof(CanEdit));
        Raise(nameof(CanSend));
        Raise(nameof(SendTip));
        Raise(nameof(IsSending));
        Raise(nameof(IsSent));
        Raise(nameof(HasFailed));
        Raise(nameof(Status));
        Raise(nameof(StatusIsError));
    }

    private void OnLanguageChanged()
    {
        Raise(nameof(MessageHint));
        Raise(nameof(Remaining));
        Raise(nameof(SendTip));
        Raise(nameof(Status));
    }
}
