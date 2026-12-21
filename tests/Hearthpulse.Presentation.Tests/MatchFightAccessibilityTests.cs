using System.Windows.Threading;
using Avalonia.Automation.Provider;
using Hearthpulse.Core;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using AvaPeer = Avalonia.Automation.Peers.AutomationPeer;
using WpfPeer = System.Windows.Automation.Peers.AutomationPeer;
using WpfPeers = System.Windows.Automation.Peers;

namespace Hearthpulse.Presentation.Tests;

/// <summary>Navigate to a Duo battle and back by the names and patterns exposed by the actual controls.</summary>
public sealed class MatchFightAccessibilityTests
{
    private static HistoryStore History() => TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));

    [Fact]
    public void Wpf_opens_the_named_battle_and_returns_to_its_round() => WpfThread.RunFresh(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var match = new Hearthpulse.App.Main.Match.MatchViewModel(new Hearthpulse.App.Main.MainViewModel(History(), new AppSettings(), TestApp.Data));
        var view = new Hearthpulse.App.Main.Match.MatchView { DataContext = match };
        var window = new System.Windows.Window
        {
            Content = view, Width = 1240, Height = 1100, ShowActivated = false, ShowInTaskbar = false, Left = -20000, Top = 0,
            WindowStartupLocation = System.Windows.WindowStartupLocation.Manual,
        };
        window.Show();
        try
        {
            var page = MatchFightLinkTests.Page(duos: true);
            match.Show(page);
            match.SetTab.Execute("Rounds");
            void Invoke(string name)
            {
                Pump();
                window.UpdateLayout();
                var peers = Walk(WpfPeers.UIElementAutomationPeer.CreatePeerForElement(window)).ToList();
                var buttons = peers.Where(p => p.GetAutomationControlType() == WpfPeers.AutomationControlType.Button
                    && p.IsControlElement() && !p.IsOffscreen()).ToList();
                var button = Assert.Single(buttons, p => p.GetName() == name);
                Assert.IsAssignableFrom<System.Windows.Automation.Provider.IInvokeProvider>(button.GetPattern(WpfPeers.PatternInterface.Invoke)).Invoke();
                Pump();
            }

            Invoke(Loc.F("Match.Fight.ShowInReplayName", 1));
            Assert.True(match.ShowReplay);
            Assert.Equal(page.CombatFrame(1), match.Frame);
            Invoke(Loc.F("Match.Fight.BackToRound", 1));
            Assert.True(match.ShowRounds);
            Assert.Same(match.Rounds[0], match.RequestedRound);
        }
        finally
        {
            match.Clear();
            window.Close();
            Pump();
        }
    });

    private static IEnumerable<WpfPeer> Walk(WpfPeer peer)
    {
        yield return peer;
        foreach (var child in peer.GetChildren() ?? [])
        {
            foreach (var item in Walk(child))
            {
                yield return item;
            }
        }
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    [Fact]
    public void Avalonia_opens_the_named_battle_and_returns_to_its_round() => AvaloniaSkia.Run(() =>
    {
        Loc.Instance.SetLanguage(Loc.Russian);
        var match = new Hearthpulse.UI.Main.Match.MatchViewModel(new Hearthpulse.UI.Main.MainViewModel(History(), new AppSettings(), TestApp.Data));
        var view = new Hearthpulse.UI.Main.Match.MatchView { DataContext = match };
        var window = new Avalonia.Controls.Window { Width = 1240, Height = 1100, Content = view };
        window.Show();
        try
        {
            var page = MatchFightLinkTests.Page(duos: true);
            match.Show(page);
            match.SetTab.Execute("Rounds");
            void Invoke(string name)
            {
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var peers = Walk(Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(window)).ToList();
                var buttons = peers.Where(p => p.GetAutomationControlType() == Avalonia.Automation.Peers.AutomationControlType.Button
                    && p.IsControlElement() && !p.IsOffscreen()).ToList();
                var button = Assert.Single(buttons, p => p.GetName() == name);
                Assert.IsAssignableFrom<IInvokeProvider>(button.GetProvider<IInvokeProvider>()).Invoke();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            }

            Invoke(Loc.F("Match.Fight.ShowInReplayName", 1));
            Assert.True(match.ShowReplay);
            Assert.Equal(page.CombatFrame(1), match.Frame);
            Invoke(Loc.F("Match.Fight.BackToRound", 1));
            Assert.True(match.ShowRounds);
            Assert.Same(match.Rounds[0], match.RequestedRound);
        }
        finally
        {
            match.Clear();
            window.Close();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
    });

    private static IEnumerable<AvaPeer> Walk(AvaPeer peer)
    {
        yield return peer;
        foreach (var child in peer.GetChildren())
        {
            foreach (var item in Walk(child))
            {
                yield return item;
            }
        }
    }
}
