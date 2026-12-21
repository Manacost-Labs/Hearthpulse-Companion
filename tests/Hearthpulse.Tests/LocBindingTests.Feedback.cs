using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Diagnostics;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Feedback;

namespace Hearthpulse.Tests;

/// <summary>
/// The feedback dialog in the Avalonia views (docs/report-a-problem.md, "Feedback"): the form's bindings, what the window
/// shows while a message is on its way, after a failed send and after a sent one, and that the sidebar's row and the
/// BETA flag open one dialog. The WPF twin of the first is <c>FeedbackWindowXamlTests</c>.
/// </summary>
public sealed partial class LocBindingTests
{
    [Theory]
    [InlineData("en")]
    [InlineData("ru")]
    public void Feedback_dialog_shows_the_form_and_every_state_of_a_send(string language) => Headless.Run(() =>
    {
        const string typed = "The paladin deck shows a 0 % win rate over 12 games";
        Loc.Instance.SetLanguage(language);
        var app = Application.Current!;
        var theme = Theme();
        var data = Directory.CreateTempSubdirectory("hp-feedback-view-").FullName;
        var answer = new TaskCompletionSource<FeedbackOutcome>();
        var sent = new List<FeedbackMessage>();
        var model = new FeedbackViewModel(data, "0.16.0", message =>
        {
            sent.Add(message);
            return answer.Task;
        })
        { Background = BackgroundWork.Inline, Page = "Overview" };
        var archives = 0;
        var window = new FeedbackWindow(model, () => archives++);
        try
        {
            Show(window);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            // The empty form: nothing to send yet, and the button says why.
            Assert.Equal(Loc.T("Feedback.Title"), window.Title);
            var message = Named<TextBox>(window, "MessageInput");
            var send = Named<Button>(window, "SendButton");
            var status = Named<TextBlock>(window, "StatusLine");
            var form = Named<Grid>(window, "Form");
            var openForm = Named<Button>(window, "OpenFormButton");
            var another = Named<Button>(window, "AnotherButton");
            Assert.True(Named<RadioButton>(window, "KindBug").IsChecked);
            Assert.Equal(Loc.T("Feedback.Hint.Bug"), message.PlaceholderText);
            Assert.Equal(FeedbackMessage.MaxMessage, message.MaxLength);
            Assert.Equal(FeedbackMessage.MaxContact, Named<TextBox>(window, "ContactInput").MaxLength);
            Assert.Equal(Loc.T("Feedback.ContactHint"), Named<TextBox>(window, "ContactInput").PlaceholderText);
            Assert.True(Named<CheckBox>(window, "AttachSwitch").IsChecked);
            Assert.Equal(Loc.T("Feedback.Sends"), Named<TextBlock>(window, "SendsLine").Text);
            Assert.False(send.IsEnabled);
            Assert.Equal(Loc.T("Feedback.SendEmptyTip"), ToolTip.GetTip(send));
            Assert.True(ToolTip.GetShowOnDisabled(send));
            // Enter in the box adds a line: only the button sends.
            Assert.False(send.IsDefault);
            Assert.True(status.IsEffectivelyVisible);
            Assert.True(string.IsNullOrEmpty(status.Text));
            Assert.Equal(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(status));
            Assert.True(Named<Button>(window, "ArchiveButton").IsEffectivelyVisible);
            Assert.False(openForm.IsEffectivelyVisible);
            Assert.False(another.IsEffectivelyVisible);
            Assert.False(Named<TextBlock>(window, "SentMark").IsEffectivelyVisible);

            // The count of characters left shows near the site's limit only.
            var remaining = Named<TextBlock>(window, "RemainingLine");
            Assert.True(string.IsNullOrEmpty(remaining.Text));
            message.Text = new string('x', FeedbackMessage.MaxMessage - 100);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Loc.P("Feedback.Remaining", 100), remaining.Text);

            Named<RadioButton>(window, "KindIdea").IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Loc.T("Feedback.Hint.Idea"), message.PlaceholderText);
            Named<RadioButton>(window, "KindData").IsChecked = true;
            message.Text = typed;
            Dispatcher.UIThread.RunJobs();
            Assert.True(model.IsData);
            Assert.Equal(Loc.T("Feedback.Hint.Data"), message.PlaceholderText);
            Assert.True(send.IsEnabled);
            Assert.Null(ToolTip.GetTip(send));

            // On its way: the form holds still.
            send.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Single(sent);
            Assert.Equal(Loc.T("Feedback.Sending"), status.Text);
            Assert.False(message.IsEnabled);
            Assert.False(send.IsEnabled);

            // Failed: the text stays, the line says what to do in the error colour, GitHub's form is offered.
            answer.SetResult(FeedbackOutcome.NotAvailable);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Loc.T("Feedback.Failed.NotAvailable"), status.Text);
            Assert.Contains("error", status.Classes);
            Assert.Equal(typed, message.Text);
            Assert.True(message.IsEnabled);
            Assert.True(send.IsEnabled);
            Assert.True(openForm.IsEffectivelyVisible);

            // Sent: the thanks take the form's place.
            answer = new TaskCompletionSource<FeedbackOutcome>();
            answer.SetResult(FeedbackOutcome.Sent);
            send.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, sent.Count);
            Assert.Equal(sent[0].Id, sent[1].Id);
            Assert.False(form.IsEffectivelyVisible);
            Assert.False(Named<TextBlock>(window, "IntroLine").IsEffectivelyVisible);
            Assert.True(Named<TextBlock>(window, "SentMark").IsEffectivelyVisible);
            Assert.Equal(Loc.T("Feedback.Sent"), status.Text);
            Assert.DoesNotContain("error", status.Classes);
            Assert.False(send.IsEffectivelyVisible);
            Assert.False(Named<WrapPanel>(window, "OtherWays").IsEffectivelyVisible);
            Assert.True(another.IsEffectivelyVisible);

            another.Command!.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(form.IsEffectivelyVisible);
            Assert.True(string.IsNullOrEmpty(message.Text));
            Assert.True(Named<RadioButton>(window, "KindData").IsChecked);
            Assert.True(string.IsNullOrEmpty(status.Text));

            Named<Button>(window, "ArchiveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1, archives);
        }
        finally
        {
            window.Close();
            model.Detach();
            app.Styles.Remove(theme);
            // The tests after this one expect the language the run starts in.
            Loc.Instance.SetLanguage(Loc.English);
            Dispatcher.UIThread.RunJobs();
            Directory.Delete(data, recursive: true);
        }
    });

    [Fact]
    public void Feedback_row_and_beta_flag_open_one_dialog() => Headless.Run(() =>
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var app = Application.Current!;
        var theme = Theme();
        // The view opens the dialog itself, so the default font goes on the app: the headless run has no Manrope or Rubik.
        app.Resources["UiFont"] = FontFamily.Default;
        app.Resources["DisplayFont"] = FontFamily.Default;
        var model = new MainViewModel(TestHistory.At(Path.Combine(AppPaths.Root, $"hp-feedback-{Guid.NewGuid():N}.db")), new AppSettings(), TestDataFolder.App)
        {
            SendFeedback = _ => Task.FromResult(FeedbackOutcome.Sent),
        };
        var view = new MainView { DataContext = model };
        var main = new Window { Width = 1260, Height = 840, Content = view };
        try
        {
            main.Show();
            Dispatcher.UIThread.RunJobs();
            view.ShowPage("History");
            Dispatcher.UIThread.RunJobs();

            Named<Button>(view, "FeedbackButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            var dialog = Assert.Single(main.OwnedWindows.OfType<FeedbackWindow>());
            var form = Assert.IsType<FeedbackViewModel>(dialog.DataContext);
            Assert.Equal("History", form.Page);
            Assert.Equal(Loc.T("Feedback.Title"), dialog.Title);

            form.Message = "Текст, который не должен пропасть";
            Named<Button>(view, "BetaLink").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.Same(dialog, Assert.Single(main.OwnedWindows.OfType<FeedbackWindow>()));

            // Closed and opened again: a new window on the same form, the unsent text still in it.
            dialog.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.Empty(main.OwnedWindows.OfType<FeedbackWindow>());
            Named<Button>(view, "BetaLink").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            var again = Assert.Single(main.OwnedWindows.OfType<FeedbackWindow>());
            Assert.NotSame(dialog, again);
            Assert.Same(form, again.DataContext);
            Assert.Equal("Текст, который не должен пропасть", Named<TextBox>(again, "MessageInput").Text);
            again.Close();
        }
        finally
        {
            main.Close();
            app.Resources.Remove("UiFont");
            app.Resources.Remove("DisplayFont");
            app.Styles.Remove(theme);
            Loc.Instance.SetLanguage(Loc.English);
            Dispatcher.UIThread.RunJobs();
        }
    });
}
