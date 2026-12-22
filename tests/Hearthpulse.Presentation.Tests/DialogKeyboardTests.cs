using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Decks;
using Hearthpulse.App.Main.Feedback;
using Hearthpulse.App.Main.Report;
using Hearthpulse.App.Main.Share;
using Hearthpulse.Core;
using Hearthpulse.Core.Diagnostics;
using Hearthpulse.Core.Localization;
using Hearthpulse.Tests;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The dialogs of the WPF app under the keyboard: the focus starts on the first thing to do, Tab reads the window in
/// order (<see cref="KeyboardWalk"/>), Esc closes it and the window under it keeps its own focus. The Avalonia twin is
/// <c>DialogKeyboardAvaloniaTests</c> in Hearthpulse.Tests.
/// </summary>
public sealed class DialogKeyboardTests
{
    [Theory]
    [InlineData("feedback", "MessageInput")]
    [InlineData("report", "SaveButton")]
    [InlineData("deck", "CopyButton")]
    [InlineData("recap", "CopyButton")]
    [InlineData("year", "ShareButton")]
    public void A_dialog_starts_inside_reads_in_order_and_closes_on_escape(string dialog, string first) => WpfThread.RunFresh(() =>
    {
        foreach (var language in new[] { Loc.Russian, Loc.English })
        {
            Loc.Instance.SetLanguage(language);
            var opener = new Button { Content = "Opener" };
            var owner = OffScreen(new Window { Width = 300, Height = 200, Content = opener });
            owner.Show();
            opener.Focus();
            var window = OffScreen(Dialog(dialog));
            window.Owner = owner;
            var closed = false;
            window.Closed += (_, _) => closed = true;
            window.Show();
            Pump();
            Assert.Equal(first, (FocusManager.GetFocusedElement(window) as FrameworkElement)?.Name);
            var stops = KeyboardOrderTests.Walk(window);
            Assert.NotEmpty(stops);
            Assert.Empty(KeyboardWalk.Problems(stops));

            AccessKeyManager.ProcessKey(PresentationSource.FromVisual(window), "\x1B", isMultiple: false);
            Pump();
            Assert.True(closed);
            Assert.Same(opener, FocusManager.GetFocusedElement(owner));
            owner.Close();
        }
    });

    private static Window Dialog(string dialog)
    {
        var settings = new AppSettings();
        switch (dialog)
        {
            case "feedback":
                return new FeedbackWindow(new FeedbackViewModel(Directory.CreateTempSubdirectory("hp-dialog-").FullName, "0.16.0", _ => throw new InvalidOperationException("nothing is sent"))
                { Background = BackgroundWork.Inline, Page = "Overview" }, () => { });
            case "report":
                var data = Directory.CreateTempSubdirectory("hp-dialog-").FullName;
                File.WriteAllText(Path.Combine(data, "hearthpulse.log"), "INFO Started\n");
                var report = new ReportProblemWindow(new ReportProblemViewModel(data, null, "0.16.0") { FindGameLogs = _ => GameLogsLookup.NotFound, Background = BackgroundWork.Inline });
                Assert.True(report.LoadAsync().IsCompletedSuccessfully);
                return report;
            case "deck":
                var row = new DeckListRow("CARD", "Card", 1, "LEGENDARY", "★");
                return new ShareWindow(new ShareViewModel(ShareKind.Deck, new DeckPictureCard("Deck", "Mage", "HERO_08", "30 cards", "CODE", [row], [row], [], [new ManaCurveBar("1", 1, 1)]), "Deck image", "file", settings, null));
            case "recap":
                var recap = new SessionRecapCard("November 6", [new RecapSection("Ranked · Standard", "HERO_04", [new ShareStat("Games", "6", "83%", 1)], [])], "empty");
                return new ShareWindow(new ShareViewModel(ShareKind.SessionRecap, recap, "Session recap", "file", settings, "Streamer#1"));
            default:
                var year = new YearCard("Hearthpulse 2026 in review", "sub", "2026", "Year in review", new ShareStat("Games this year", "73"), [new ShareStat("Time played", "12 h")], [], "empty");
                return new YearReviewWindow(new ShareViewModel(ShareKind.Year, year, "Year", "file", settings, null));
        }
    }

    private static Window OffScreen(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        (window.Left, window.Top) = (-20000, -20000);
        window.ShowActivated = false;
        return window;
    }

    private static void Pump() => Dispatcher.CurrentDispatcher.Invoke(static () => { }, DispatcherPriority.ApplicationIdle);
}
