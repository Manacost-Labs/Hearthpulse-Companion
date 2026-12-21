using Avalonia.Controls;
using Hearthpulse.Core;
using Hearthpulse.Core.Diagnostics;
using Hearthpulse.Core.Tracking;
using Hearthpulse.Core.Updates;
using Hearthpulse.UI;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Feedback;

namespace Hearthpulse.Desktop;

/// <summary>
/// <c>--render-ui</c>, group <c>report</c>, as WPF's <c>DevRender.Feedback.cs</c>: the feedback dialog empty, with a
/// message on its way, after a failed send and after a sent one, then the sidebar's foot in its other states. The
/// sender is a stand-in: nothing leaves the machine.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderFeedbackWindowAsync(Window main, string folder)
    {
        var answer = new TaskCompletionSource<FeedbackOutcome>();
        var model = new FeedbackViewModel(AppPaths.Root, UpdateService.CurrentVersion, _ => answer.Task) { Page = "Standard" };
        var window = new FeedbackWindow(model, () => { });
        try
        {
            window.Show(main);
            await Save(window, Path.Combine(folder, "feedback-window.png"));

            model.IsData = true;
            model.Message = "У колоды паладина на странице «Стандарт» показан винрейт 0 % при 12 играх, хотя в истории восемь побед. После перезапуска цифра та же.";
            model.Contact = "discord: innkeeper";
            var sending = model.SendAsync();
            await Save(window, Path.Combine(folder, "feedback-window-sending.png"));

            answer.SetResult(FeedbackOutcome.RateLimited);
            await sending;
            await Save(window, Path.Combine(folder, "feedback-window-failed.png"));

            answer = new TaskCompletionSource<FeedbackOutcome>();
            answer.SetResult(FeedbackOutcome.Sent);
            await model.SendAsync();
            await Save(window, Path.Combine(folder, "feedback-window-sent.png"));
        }
        finally
        {
            window.Close();
            model.Detach();
        }
    }

    /// <summary>
    /// The foot with the overlay off beside a Hearthstone that is running and not connected yet
    /// (<c>main-sidebar-off.png</c>), connected with the overlay on (<c>main-sidebar-connected.png</c>) and the same in
    /// the compact layout at 420 (<c>main-sidebar-compact.png</c>).
    /// </summary>
    private static async Task RenderSidebarFootAsync(Window main, MainView view, AppHost host, string folder)
    {
        var overlay = host.Settings.OverlayEnabled;
        var width = main.Width;
        try
        {
            host.Settings.OverlayEnabled = false;
            view.SyncOverlaySwitch();
            host.Main.Apply(LiveSnapshot.Empty with { HearthstoneRunning = true });
            await Save(main, Path.Combine(folder, "main-sidebar-off.png"));

            host.Settings.OverlayEnabled = true;
            view.SyncOverlaySwitch();
            host.Main.Apply(LiveSnapshot.Empty with { HearthstoneRunning = true, MemoryAttached = true });
            await Save(main, Path.Combine(folder, "main-sidebar-connected.png"));

            main.Width = 420;
            await Task.Delay(300);
            await Save(main, Path.Combine(folder, "main-sidebar-compact.png"));
        }
        finally
        {
            main.Width = width;
            host.Settings.OverlayEnabled = overlay;
            view.SyncOverlaySwitch();
            host.Main.Apply(LiveSnapshot.Empty);
        }
    }
}
