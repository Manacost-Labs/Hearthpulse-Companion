using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using WpfMain = Hearthpulse.App.Main.MainViewModel;
using WpfWindow = Hearthpulse.App.Main.MainWindow;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// Standard in the real WPF main window: its stage, figures and decks read to UI Automation and fit the minimum window.
/// </summary>
public sealed class ConstructedPageWindowTests
{
    [Fact]
    public void Standard_reads_out_the_deck_on_its_stage_its_figures_and_its_decks() => WpfThread.RunFresh(() =>
    {
        var history = HistoryStore.InMemory();
        for (var i = 0; i < 4; i++)
        {
            Assert.True(history.Add(new GameRecord
            {
                Key = "page-ct-" + i,
                StartedAt = DateTime.Now.AddMinutes(-90 + (i * 10)),
                EndedAt = DateTime.Now.AddMinutes(-82 + (i * 10)),
                Mode = "Ranked", GameType = "GT_RANKED", Format = "FT_STANDARD", PlayerClass = "MAGE", OpponentClass = "PRIEST", DeckName = "Tempo Mage", Result = i == 0 ? "Loss" : "Win", Turns = 8,
            }));
        }

        var model = new WpfMain(history, new AppSettings(), TestApp.Data) { Background = BackgroundWork.Inline };
        Assert.True(model.RefreshAsync().IsCompleted, "the refresh ran on the caller");
        var window = Open(model, 1280);
        try
        {
            window.ShowPage("Standard");
            Idle();
            var page = window.PageConstructed;
            Assert.True(model.CtBoard.Game!.IsDeck);
            string[] spoken = [model.CtBoard.Game.Name, .. model.CtOverview.Figures.SelectMany(f => new[] { f.Value, f.Line1 }), .. model.DecksShown.Select(d => d.Spoken)];
            var names = PeerNames(page);
            Assert.All(spoken, name => Assert.Contains(name, names));

            // The minimum window: every figure still ends inside the page.
            window.Width = 1040;
            Idle();
            var figures = Visuals(page.CtFigures).OfType<FrameworkElement>().Where(e => e.DataContext is Hearthpulse.App.Main.Home.HomeFigure).ToList();
            Assert.NotEmpty(figures);
            Assert.All(figures, f => Assert.True(f.TranslatePoint(new Point(f.ActualWidth, 0), page).X <= page.ActualWidth));
        }
        finally
        {
            window.CloseForReal();
        }
    });

    private static WpfWindow Open(WpfMain model, double width)
    {
        var window = new WpfWindow(model)
        {
            WindowStartupLocation = WindowStartupLocation.Manual,
            Left = -20000, Top = -20000, Width = width, Height = 840,
            ShowActivated = false, ShowInTaskbar = false,
        };
        window.Show();
        Idle();
        return window;
    }

    private static List<string> PeerNames(UIElement page)
    {
        var names = new List<string>();
        void Walk(AutomationPeer peer)
        {
            names.Add(peer.GetName());
            foreach (var child in peer.GetChildren() ?? [])
            {
                Walk(child);
            }
        }

        Walk(UIElementAutomationPeer.CreatePeerForElement(page));
        return names;
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Visuals(child))
            {
                yield return deeper;
            }
        }
    }

    /// <summary>Runs what the dispatcher has queued, idle work included.</summary>
    private static void Idle()
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.SystemIdle, () => frame.Continue = false);
        Dispatcher.PushFrame(frame);
    }
}
