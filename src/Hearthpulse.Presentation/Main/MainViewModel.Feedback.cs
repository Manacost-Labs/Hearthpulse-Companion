using Hearthpulse.Core.Diagnostics;
using Hearthpulse.Core.Updates;
#if HEARTHPULSE_WPF
using Hearthpulse.App.Main.Feedback;
#else
using Hearthpulse.UI.Main.Feedback;
#endif

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Main;
#else
namespace Hearthpulse.UI.Main;
#endif

/// <summary>Feedback to the site (docs/report-a-problem.md, "Feedback"): the sidebar's button and the BETA flag open its dialog.</summary>
public sealed partial class MainViewModel
{
    private FeedbackViewModel? _feedback;

    /// <summary>Sends a feedback message, swapped in tests and renders; the app's sender writes to the account center's journal.</summary>
    internal Func<FeedbackMessage, Task<FeedbackOutcome>>? SendFeedback { get; set; }

    /// <summary>
    /// The feedback dialog's model, one for the whole run: an unsent text and a failed send are there when the dialog
    /// opens again. <paramref name="page"/> is the page that is open now.
    /// </summary>
    public FeedbackViewModel Feedback(string? page)
    {
        _feedback ??= new FeedbackViewModel(DataFolder, UpdateService.CurrentVersion,
            message => SendFeedback is { } send ? send(message) : FeedbackClient.ForApp(_account?.Activity).SendAsync(message)) { Background = Background };
        _feedback.Page = page;
        _feedback.Reopen();
        return _feedback;
    }
}
