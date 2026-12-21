using System.Windows;
using Hearthpulse.App.Main.Feedback;
using Hearthpulse.App.Main.Report;
using Hearthpulse.Core;

namespace Hearthpulse.App.Main;

/// <summary>
/// Feedback (docs/report-a-problem.md): the sidebar's Feedback row and the BETA flag open the feedback dialog, one at
/// a time; its archive button opens "Report a problem", as Settings → About's button does.
/// </summary>
public partial class MainWindow
{
    private FeedbackWindow? _feedback;

    private void OnFeedback(object sender, RoutedEventArgs e)
    {
        if (_feedback is { } open)
        {
            if (open.WindowState == WindowState.Minimized)
            {
                open.WindowState = WindowState.Normal;
            }

            open.Activate();
            return;
        }

        _feedback = FeedbackWindow.Open(this, _viewModel.Feedback(CurrentPage),
            () => ReportProblemWindow.OpenAsync(this, _viewModel.ReportProblem()).Forget("Report a problem: opening"));
        _feedback.Closed += (_, _) => _feedback = null;
    }
}
