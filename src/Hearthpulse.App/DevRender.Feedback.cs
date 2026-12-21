using System.IO;
using System.Windows;
using Hearthpulse.App.Main.Feedback;
using Hearthpulse.Core;
using Hearthpulse.Core.Diagnostics;
using Hearthpulse.Core.Tracking;
using Hearthpulse.Core.Updates;

namespace Hearthpulse.App;

/// <summary>
/// <c>--render-ui</c>, group <c>report</c>: the feedback dialog (docs/report-a-problem.md, "Feedback") empty, with a
/// message on its way, after a failed send and after a sent one, then the sidebar's foot in its other states. The
/// sender is a stand-in: nothing leaves the machine.
/// </summary>
public partial class App
{
    private async Task RenderFeedbackWindowAsync(string folder)
    {
        var answer = new TaskCompletionSource<FeedbackOutcome>();
        var model = new FeedbackViewModel(AppPaths.Root, UpdateService.CurrentVersion, _ => answer.Task) { Page = "Standard" };
        var window = new FeedbackWindow(model, () => { })
        {
            Owner = _main, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false,
        };
        try
        {
            window.Show();
            await ShotAsync(window, folder, "feedback-window.png");

            model.IsData = true;
            model.Message = "У колоды паладина на странице «Стандарт» показан винрейт 0 % при 12 играх, хотя в истории восемь побед. После перезапуска цифра та же.";
            model.Contact = "discord: innkeeper";
            var sending = model.SendAsync();
            await ShotAsync(window, folder, "feedback-window-sending.png");

            answer.SetResult(FeedbackOutcome.RateLimited);
            await sending;
            await ShotAsync(window, folder, "feedback-window-failed.png");

            answer = new TaskCompletionSource<FeedbackOutcome>();
            answer.SetResult(FeedbackOutcome.Sent);
            await model.SendAsync();
            await ShotAsync(window, folder, "feedback-window-sent.png");
        }
        finally
        {
            window.Close();
            model.Detach();
        }
    }

    /// <summary>
    /// The foot with the overlay off beside a Hearthstone that is running and not connected yet
    /// (<c>main-sidebar-off.png</c>), and connected with the overlay on (<c>main-sidebar-connected.png</c>). Waiting
    /// for Hearthstone with the overlay on is in every other main-window frame.
    /// </summary>
    private async Task RenderSidebarFootAsync(string folder)
    {
        var overlay = _settings.OverlayEnabled;
        try
        {
            _settings.OverlayEnabled = false;
            _main.SyncOverlaySwitch();
            _mainViewModel.Apply(LiveSnapshot.Empty with { HearthstoneRunning = true });
            await ShotAsync(_main, folder, "main-sidebar-off.png");

            _settings.OverlayEnabled = true;
            _main.SyncOverlaySwitch();
            _mainViewModel.Apply(LiveSnapshot.Empty with { HearthstoneRunning = true, MemoryAttached = true });
            await ShotAsync(_main, folder, "main-sidebar-connected.png");
        }
        finally
        {
            _settings.OverlayEnabled = overlay;
            _main.SyncOverlaySwitch();
            _mainViewModel.Apply(LiveSnapshot.Empty);
        }
    }
}
