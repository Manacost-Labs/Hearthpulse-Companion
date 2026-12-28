using System.Reflection;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main;
using Hearthpulse.App.Main.Match;
using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Progression;
using Hearthpulse.Tests;
using Xunit.Abstractions;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// Tab through every page of the WPF main window, as a keyboard player meets it: each stop has a name, shows the
/// focus and follows the one before it as read (<see cref="KeyboardWalk"/>). The Avalonia twin is
/// <c>KeyboardOrderAvaloniaTests</c> in Hearthpulse.Tests.
/// </summary>
public sealed class KeyboardOrderTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(Loc.English)]
    [InlineData(Loc.Russian)]
    public void Tab_reads_every_page_in_order_and_every_stop_is_named_and_shown(string language) => MainTour.WithMain(language, new Size(1260, 840), 1, (window, model) =>
    {
        var problems = new List<string>();
        void Check(string page, bool sidebar = false)
        {
            MainTour.Pump();
            Note(page, [.. Walk(window).Where(s => sidebar || s.Place != "Sidebar")], problems);
        }

        Check("Sidebar", sidebar: true);
        MainTour.Visit(window, model, page => Check(page));

        // The wizard keeps Tab inside, from the control it takes the focus to.
        for (var step = 0; step < MainViewModel.SetupStepKeys.Count; step++)
        {
            model.ShowSetup(step);
            MainTour.Pump();
            var stops = Walk(window, FocusManager.GetFocusedElement(window) as FrameworkElement);
            // Read from its first control: a step keeps the focus on Next, and Tab comes round to Skip.
            var first = Math.Max(0, stops.FindIndex(s => s.Kind == "Button#SkipButton"));
            Note("Setup " + step, [.. stops.Skip(first), .. stops.Take(first)], problems);
            problems.AddRange(stops.Where(s => s.Place is not ("SetupWizard#Setup" or "ScrollViewer#LookGallery") && !s.Place.StartsWith("MigrationCard", StringComparison.Ordinal))
                .Select(s => $"Setup {step}: left the wizard: {s}"));
        }

        Assert.True(problems.Count == 0, string.Join('\n', problems));
    });

    [Fact]
    public void A_deck_a_match_and_the_setup_take_the_focus_and_give_it_back() => MainTour.WithMain(Loc.English, new Size(1260, 840), 1, (window, model) =>
    {
        FrameworkElement? Focused()
        {
            MainTour.Pump();
            return FocusManager.GetFocusedElement(window) as FrameworkElement;
        }

        List<Button> Rows<T>()
        {
            MainTour.Pump();
            return [.. Visuals(window).OfType<Button>().Where(b => b.IsVisible && b.DataContext is T).DistinctBy(b => b.DataContext)];
        }

        void Open(Button row)
        {
            FocusManager.SetFocusedElement(window, row);
            row.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, row));
            row.Command?.Execute(row.CommandParameter);
        }

        window.ShowPage("Standard");
        MainTour.Pump();
        var deck = model.DeckFamiliesShown[0].Key;
        Open(Rows<HomeDeck>()[0]);
        Assert.True(model.DeckOpen);
        Assert.Equal("BackButton", Focused()?.Name);
        Assert.True(model.GoBack("Standard"));
        Assert.Equal(deck, (Focused()?.DataContext as HomeDeck)?.Key);

        window.ShowPage("History");
        // The second game of the list: the focus comes back to it, not to the list's first.
        var card = Rows<LibraryCard>()[1];
        var game = ((LibraryCard)card.DataContext).HistoryKey!;
        var frame = Assert.IsType<ScrollViewer>(window.FindName("PageMatch"));
        Assert.Null(frame.Content);
        FocusManager.SetFocusedElement(window, card);
        MatchView? details = null;
        for (var visit = 0; visit < 2; visit++)
        {
            MainTour.Wait(model.OpenMatchPageAsync(game));
            // Inline loading can finish before WPF binds the new control. Focused pumps the dispatcher.
            Assert.True(Focused() is { Name: "BackButton" or "MatchDetails" });
            var current = Assert.IsType<MatchView>(frame.Content);
            Assert.Same(model.MatchPage, current.DataContext);
            details ??= current;
            Assert.Same(details, current);
            Assert.True(model.GoBack("History"));
            Assert.Equal(game, (Focused()?.DataContext as LibraryCard)?.HistoryKey);
        }

        // The wizard's opener takes the focus back; a player who had none lands on the page's sidebar button.
        window.ShowPage("Arena");
        var opener = (Button)window.FindName("FeedbackButton");
        FocusManager.SetFocusedElement(window, opener);
        model.ShowSetup(0);
        Assert.Equal("SkipButton", Focused()?.Name);
        Assert.True(model.CloseSetupOnEscape());
        Assert.Same(opener, Focused());
        FocusManager.SetFocusedElement(window, null);
        model.ShowSetup(0);
        Assert.Equal("SkipButton", Focused()?.Name);
        Assert.True(model.CloseSetupOnEscape());
        Assert.Equal("NavArena", Focused()?.Name);
    });

    [Fact]
    public void The_theme_gallery_is_one_tab_stop_with_arrows_inside() => MainTour.WithMain(Loc.English, new Size(1260, 840), 1, (window, model) =>
    {
        window.ShowPage("Settings");
        window.ShowSettingsTab("Appearance");
        MainTour.Pump();
        Assert.Single(Walk(window), s => model.Themes.Any(t => t.Name == s.Name));
        var tiles = Visuals(window).OfType<Button>().Where(b => b is { DataContext: ThemeChoice, IsVisible: true }).ToList();
        Assert.Same(tiles[1], tiles[0].PredictFocus(FocusNavigationDirection.Right));
        var below = Assert.IsType<Button>(tiles[0].PredictFocus(FocusNavigationDirection.Down));
        Assert.Contains(below, tiles);
    });

    private void Note(string page, List<TabStop> stops, List<string> problems)
    {
        output.WriteLine($"=== {page}: {stops.Count}\n  " + string.Join("\n  ", stops));
        problems.AddRange(KeyboardWalk.Problems(stops).Select(p => page + ": " + p));
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var nested in Visuals(child))
            {
                yield return nested;
            }
        }
    }

    /// <summary>
    /// The order WPF's own Tab takes, from the window's start or from a control: the window is never activated here, so no
    /// key can be pressed in it, and the framework's search is asked directly.
    /// </summary>
    internal static List<TabStop> Walk(Window window, FrameworkElement? from = null)
    {
        _ = Peers(UIElementAutomationPeer.CreatePeerForElement(window)).Count();
        var navigation = typeof(KeyboardNavigation).GetProperty("Current", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        typeof(KeyboardNavigation).GetField("_navigationProperty", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(navigation, KeyboardNavigation.TabNavigationProperty);
        var next = typeof(KeyboardNavigation).GetMethod("GetNextTab", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var group = typeof(KeyboardNavigation).GetMethod("GetGroupParent", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(DependencyObject), typeof(bool)])!;
        var found = from is null ? [] : new List<DependencyObject> { from };
        var at = (DependencyObject?)from ?? window;
        while (true)
        {
            at = (DependencyObject)next.Invoke(navigation, [at, Equals(at, window) ? window : group.Invoke(navigation, [at, true]), Equals(at, window)])!;
            if (at is null || found.Contains(at) || found.Count > 400)
            {
                return [.. found.OfType<FrameworkElement>().Select(e => Stop(e, window))];
            }

            found.Add(at);
        }
    }

    private static TabStop Stop(FrameworkElement element, Window window)
    {
        var box = element.TransformToAncestor(window).TransformBounds(new Rect(element.RenderSize));
        var peer = UIElementAutomationPeer.CreatePeerForElement(element);
        return new TabStop($"{element.GetType().Name}{(element.Name.Length > 0 ? "#" + element.Name : string.Empty)}", peer?.GetName() ?? string.Empty,
            box.Left, box.Top, box.Right, box.Bottom, ShowsFocus(element), Place(element));
    }

    /// <summary>A focus style of the theme's: WPF's own (a dotted black line) is lost on the dark pages. Input boxes light their edge.</summary>
    private static bool ShowsFocus(FrameworkElement element) => element is TextBoxBase or ComboBox
        || element.FocusVisualStyle is not null
        && DependencyPropertyHelper.GetValueSource(element, FrameworkElement.FocusVisualStyleProperty).BaseValueSource != BaseValueSource.Default;

    private static string Place(DependencyObject element)
    {
        for (var at = element; at is not null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is UserControl or Grid { Name: "Sidebar" or "TopBar" } || at is ScrollViewer { Name.Length: > 0 } && !Equals(at, element))
            {
                return at is FrameworkElement { Name: "Sidebar" or "TopBar" } named ? named.Name : at.GetType().Name + "#" + ((FrameworkElement)at).Name;
            }
        }

        return "window";
    }

    private static IEnumerable<AutomationPeer> Peers(AutomationPeer peer)
    {
        yield return peer;
        foreach (var nested in (peer.GetChildren() ?? []).SelectMany(Peers))
        {
            yield return nested;
        }
    }
}
