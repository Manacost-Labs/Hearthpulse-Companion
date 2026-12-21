using Avalonia.Controls;
using Avalonia.Interactivity;
using Hearthpulse.Core;
using Hearthpulse.UI.Main.Feedback;
using Hearthpulse.UI.Main.Report;

namespace Hearthpulse.UI.Main;

/// <summary>
/// Feedback (docs/report-a-problem.md): the sidebar's Feedback row and the BETA flag open the feedback dialog, one at
/// a time; its archive button opens "Report a problem", as Settings → About's button does.
/// </summary>
public partial class MainView
{
    private FeedbackWindow? _feedback;

    private void OnFeedback(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not { } model)
        {
            return;
        }

        if (_feedback is { } open)
        {
            if (open.WindowState == WindowState.Minimized)
            {
                open.WindowState = WindowState.Normal;
            }

            open.Activate();
            return;
        }

        _feedback = FeedbackWindow.Open(this, model.Feedback(CurrentPage),
            () => ReportProblemWindow.OpenAsync(this, model.ReportProblem()).Forget("Report a problem: opening"));
        _feedback.Closed += (_, _) => _feedback = null;
    }
}
