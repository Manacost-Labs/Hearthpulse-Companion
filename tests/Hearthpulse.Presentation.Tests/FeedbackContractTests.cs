using System.ComponentModel;
using Hearthpulse.Core;
using Hearthpulse.Core.Diagnostics;
using Hearthpulse.Core.Localization;
using AvaFeedback = Hearthpulse.UI.Main.Feedback.FeedbackViewModel;
using AvaMain = Hearthpulse.UI.Main.MainViewModel;
using WpfFeedback = Hearthpulse.App.Main.Feedback.FeedbackViewModel;
using WpfMain = Hearthpulse.App.Main.MainViewModel;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The feedback dialog's model in both apps (docs/report-a-problem.md, "Feedback"): nothing goes before "Send", the
/// message carries what the form says, the form holds still while it is on its way, a sent text is cleared and a failed
/// one stays with a way forward, and the main window's model keeps the form between openings.
/// </summary>
public sealed class FeedbackContractTests : IDisposable
{
    private const string Form = "https://github.com/Manacost-Labs/Hearthpulse-Companion/issues/new/choose";
    private static readonly DateTime At = new(2026, 12, 21, 18, 0, 0, DateTimeKind.Utc);
    private readonly string _root = Directory.CreateTempSubdirectory("hp-feedback-").FullName;
    private readonly List<FeedbackMessage> _sent = [];
    private readonly List<Uri> _browsed = [];
    private FeedbackOutcome _outcome = FeedbackOutcome.Sent;
    private TaskCompletionSource<FeedbackOutcome>? _pending;
    private int _ids;

    public void Dispose()
    {
        Loc.Instance.SetLanguage(Loc.English);
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // A file the test still had open: the temp folder is cleaned by the system.
        }
    }

    private Task<FeedbackOutcome> Site(FeedbackMessage message)
    {
        _sent.Add(message);
        return _pending?.Task ?? Task.FromResult(_outcome);
    }

    private dynamic Model(bool wpf, bool browserOpens = true)
    {
        Loc.Instance.SetLanguage(Loc.English);
        dynamic model = wpf ? new WpfFeedback(_root, "0.16.0", Site) : new AvaFeedback(_root, "0.16.0", Site);
        model.Page = "Decks";
        model.OpenBrowser = new Func<Uri, bool>(uri =>
        {
            _browsed.Add(uri);
            return browserOpens;
        });
        model.UtcNow = new Func<DateTime>(() => At);
        model.NewId = new Func<string>(() => $"id-{++_ids}");
        // The log is read on the test's thread: the send has finished when its task has.
        if (wpf)
        {
            model.Background = Hearthpulse.App.Infrastructure.BackgroundWork.Inline;
        }
        else
        {
            model.Background = Hearthpulse.UI.Infrastructure.BackgroundWork.Inline;
        }

        return model;
    }

    private static Task Send(dynamic model) => (Task)model.SendAsync();

    private static List<string> Changes(object model)
    {
        var names = new List<string>();
        ((INotifyPropertyChanged)model).PropertyChanged += (_, e) => names.Add(e.PropertyName!);
        return names;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nothing_goes_without_a_text(bool wpf)
    {
        var model = Model(wpf);
        Assert.False((bool)model.CanSend);
        Assert.Equal(Loc.T("Feedback.SendEmptyTip"), (string?)model.SendTip);
        Assert.True((bool)model.CanEdit);
        Assert.True((bool)model.AttachDiagnostics);
        Assert.Equal(string.Empty, (string)model.Status);

        await Send(model);
        model.Message = "  \r\n ";
        Assert.False((bool)model.CanSend);
        await Send(model);

        Assert.Empty(_sent);
        Assert.False((bool)model.HasFailed);

        model.Message = "The deck page shows 31 cards";
        Assert.True((bool)model.CanSend);
        Assert.Null((string?)model.SendTip);
        model.Detach();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_sent_message_carries_the_form_and_the_text_is_cleared(bool wpf)
    {
        File.WriteAllLines(Path.Combine(_root, DiagnosticsBundle.AppLogFile), ["INFO Started", "INFO Opponent Innkeeper#2187 joined"]);
        var model = Model(wpf);
        model.IsData = true;
        model.Message = "The deck page shows 31 cards";
        model.Contact = "discord: ivan";
        Assert.True((bool)model.CanSend);

        await Send(model);

        var message = Assert.Single(_sent);
        Assert.Equal(("id-1", "data", "The deck page shows 31 cards", "discord: ivan", "Decks"), (message.Id, message.Kind, message.Message, message.Contact, message.Page));
        Assert.Equal((wpf ? "wpf" : "avalonia", "0.16.0", "en", "2026-12-21T18:00:00Z"), (message.Ui, message.Version, message.Language, message.At));
        Assert.Equal("INFO Started\nINFO Opponent Player1#1001 joined", message.Diagnostics);

        Assert.True((bool)model.IsSent);
        Assert.False((bool)model.CanEdit);
        Assert.False((bool)model.HasFailed);
        Assert.False((bool)model.StatusIsError);
        Assert.Equal("Message sent. Thanks for helping make Hearthpulse better.", (string)model.Status);
        Assert.Equal(string.Empty, (string)model.Message);

        // "Write another": an empty form; the kind and the contact stay.
        model.WriteAnother.Execute(null);
        Assert.False((bool)model.IsSent);
        Assert.True((bool)model.CanEdit);
        Assert.False((bool)model.CanSend);
        Assert.Equal(string.Empty, (string)model.Status);
        Assert.True((bool)model.IsData);
        Assert.Equal("discord: ivan", (string)model.Contact);
        model.Detach();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Without_technical_data_neither_the_page_nor_the_log_goes(bool wpf)
    {
        File.WriteAllLines(Path.Combine(_root, DiagnosticsBundle.AppLogFile), ["INFO Started"]);
        var model = Model(wpf);
        model.Message = "An idea";
        model.AttachDiagnostics = false;

        await Send(model);

        var message = Assert.Single(_sent);
        Assert.Null(message.Page);
        Assert.Null(message.Diagnostics);
        Assert.Null(message.Contact);
        Assert.Equal("bug", message.Kind);
        model.Detach();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task While_a_message_is_on_its_way_the_form_holds_still(bool wpf)
    {
        var model = Model(wpf);
        model.Message = "The overlay froze";
        _pending = new TaskCompletionSource<FeedbackOutcome>();
        List<string> changes = Changes((object)model);

        var first = Send(model);
        Assert.True((bool)model.IsSending);
        Assert.False((bool)model.CanEdit);
        Assert.False((bool)model.CanSend);
        Assert.Equal("Sending…", (string)model.Status);
        Assert.False((bool)model.StatusIsError);
        Assert.Contains("CanEdit", changes);
        Assert.Contains("Status", changes);

        // A second press while the first is on its way sends nothing more.
        await Send(model);
        Assert.Single(_sent);

        _pending.SetResult(FeedbackOutcome.Sent);
        await first;
        Assert.False((bool)model.IsSending);
        Assert.True((bool)model.IsSent);
        model.Detach();
    }

    [Theory]
    [InlineData(true, FeedbackOutcome.Offline, "Can’t reach hearthpulse.net. Check your connection and send again. Your text is kept.")]
    [InlineData(false, FeedbackOutcome.Offline, "Can’t reach hearthpulse.net. Check your connection and send again. Your text is kept.")]
    [InlineData(true, FeedbackOutcome.NotAvailable, "The site doesn’t take messages from the app yet. Your text is kept: send it through the form on GitHub.")]
    [InlineData(false, FeedbackOutcome.RateLimited, "Too many messages within an hour. Send again later or write through the form on GitHub. Your text is kept.")]
    [InlineData(true, FeedbackOutcome.TooLarge, "The message is too large for the site. Turn off “Attach technical data” and send again.")]
    [InlineData(false, FeedbackOutcome.Refused, "The site didn’t accept the message. Your text is kept: send it through the form on GitHub.")]
    [InlineData(true, FeedbackOutcome.Failed, "The site answered with an error. Send again later or write through the form on GitHub. Your text is kept.")]
    public async Task A_failed_send_keeps_the_text_and_says_what_to_do(bool wpf, FeedbackOutcome outcome, string expected)
    {
        var model = Model(wpf);
        model.Message = "The overlay froze";
        model.Contact = "ivan@example.org";
        _outcome = outcome;

        await Send(model);

        Assert.Equal(expected, (string)model.Status);
        Assert.True((bool)model.StatusIsError);
        Assert.True((bool)model.HasFailed);
        Assert.False((bool)model.IsSent);
        Assert.Equal("The overlay froze", (string)model.Message);
        Assert.Equal("ivan@example.org", (string)model.Contact);
        // The form works again: the same press sends once more.
        Assert.True((bool)model.CanSend);

        Loc.Instance.SetLanguage(Loc.Russian);
        Assert.Equal(Loc.T("Feedback.Failed." + (outcome == FeedbackOutcome.Failed ? "Other" : outcome.ToString())), (string)model.Status);
        Assert.NotEqual(expected, (string)model.Status);
        model.Detach();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_same_text_goes_again_under_its_id_and_a_changed_one_is_a_new_message(bool wpf)
    {
        var model = Model(wpf);
        model.Message = "The overlay froze";
        _outcome = FeedbackOutcome.Offline;

        await Send(model);
        await Send(model);
        Assert.Equal(["id-1", "id-1"], _sent.Select(m => m.Id));

        model.Message = "The overlay froze after a Battlegrounds combat";
        await Send(model);
        Assert.Equal("id-2", _sent[^1].Id);

        // The next message after a sent one starts over.
        _outcome = FeedbackOutcome.Sent;
        await Send(model);
        Assert.Equal("id-2", _sent[^1].Id);
        Assert.False((bool)model.HasFailed);
        model.WriteAnother.Execute(null);
        model.Message = "The overlay froze after a Battlegrounds combat";
        await Send(model);
        Assert.Equal("id-3", _sent[^1].Id);
        model.Detach();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_kind_is_one_of_three_and_names_the_example(bool wpf)
    {
        var model = Model(wpf);
        Assert.Equal((true, false, false), ((bool)model.IsBug, (bool)model.IsData, (bool)model.IsIdea));
        Assert.Equal("For example: the odds panel stayed on screen after a Battlegrounds combat", (string)model.MessageHint);
        List<string> changes = Changes((object)model);

        model.IsIdea = true;
        // The button that lost the choice reports false after the new one took it: nothing changes.
        model.IsBug = false;

        Assert.Equal((false, false, true), ((bool)model.IsBug, (bool)model.IsData, (bool)model.IsIdea));
        Assert.Equal("For example: show the week’s win rate on Home", (string)model.MessageHint);
        Assert.Equal(["IsBug", "IsData", "IsIdea", "MessageHint"], changes);

        model.IsData = true;
        Assert.Equal("For example: a Paladin deck shows a 0% win rate over 12 games", (string)model.MessageHint);
        Loc.Instance.SetLanguage(Loc.Russian);
        Assert.StartsWith("Например: у колоды паладина", (string)model.MessageHint, StringComparison.Ordinal);
        Assert.Contains("MessageHint", changes.Skip(8));
        model.Detach();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_characters_left_show_near_the_sites_limit(bool wpf)
    {
        var model = Model(wpf);
        model.Message = new string('a', FeedbackMessage.MaxMessage - 201);
        Assert.Equal(string.Empty, (string)model.Remaining);

        model.Message = new string('a', FeedbackMessage.MaxMessage - 200);
        Assert.Equal("200 characters left", (string)model.Remaining);
        model.Message = new string('a', FeedbackMessage.MaxMessage - 1);
        Assert.Equal("1 character left", (string)model.Remaining);

        Loc.Instance.SetLanguage(Loc.Russian);
        Assert.Equal("Остался 1 знак", (string)model.Remaining);
        model.Message = new string('a', FeedbackMessage.MaxMessage - 3);
        Assert.Equal("Осталось 3 знака", (string)model.Remaining);
        model.Message = new string('a', FeedbackMessage.MaxMessage);
        Assert.Equal("Осталось 0 знаков", (string)model.Remaining);
        model.Detach();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_form_on_github_opens_and_a_browser_that_does_not_leaves_its_address(bool wpf)
    {
        var model = Model(wpf);
        model.OpenIssueForm.Execute(null);
        Assert.Equal([new Uri(Form)], _browsed);
        Assert.Equal(string.Empty, (string)model.Status);
        model.Detach();

        var stuck = Model(wpf, browserOpens: false);
        stuck.Message = "The overlay froze";
        stuck.OpenIssueForm.Execute(null);
        Assert.Equal($"Couldn’t open the browser. The form is at {Form}", (string)stuck.Status);
        Assert.True((bool)stuck.StatusIsError);

        // The next send speaks for itself.
        await Send(stuck);
        Assert.Equal("Message sent. Thanks for helping make Hearthpulse better.", (string)stuck.Status);
        Assert.False((bool)stuck.StatusIsError);
        stuck.Detach();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_main_model_keeps_one_form_between_openings(bool wpf)
    {
        Loc.Instance.SetLanguage(Loc.English);
        var history = TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));
        dynamic main = wpf ? new WpfMain(history, new AppSettings(), TestApp.Data) : new AvaMain(history, new AppSettings(), TestApp.Data);
        main.SendFeedback = new Func<FeedbackMessage, Task<FeedbackOutcome>>(Site);
        _outcome = FeedbackOutcome.NotAvailable;

        dynamic form = main.Feedback("Overview");
        form.Message = "The overlay froze";
        form.AttachDiagnostics = false;
        await Send(form);

        // Closed and opened on another page: the same form, with the text and the failed send.
        dynamic again = main.Feedback("History");
        Assert.Same((object)form, (object)again);
        Assert.Equal("History", (string)again.Page);
        Assert.Equal("The overlay froze", (string)again.Message);
        Assert.True((bool)again.HasFailed);

        _outcome = FeedbackOutcome.Sent;
        await Send(again);
        Assert.True((bool)again.IsSent);

        // The thanks do not wait for the next opening: it starts with an empty form.
        dynamic next = main.Feedback("History");
        Assert.False((bool)next.IsSent);
        Assert.Equal(string.Empty, (string)next.Message);
        Assert.Equal(string.Empty, (string)next.Status);
        Assert.Equal(2, _sent.Count);
        next.Detach();
    }
}
