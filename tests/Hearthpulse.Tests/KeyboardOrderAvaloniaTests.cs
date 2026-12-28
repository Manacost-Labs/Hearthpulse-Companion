using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Progression;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Match;
using Xunit.Abstractions;

namespace Hearthpulse.Tests;

/// <summary>
/// Tab through every page of the Avalonia main window, as a keyboard player meets it: each stop has a name,
/// shows the focus and follows the one before it as read (<see cref="KeyboardWalk"/>). The WPF twin is
/// <c>KeyboardOrderTests</c> in Hearthpulse.Presentation.Tests.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class KeyboardOrderAvaloniaTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(Loc.English)]
    [InlineData(Loc.Russian)]
    public void Tab_reads_every_page_in_order_and_every_stop_is_named_and_shown(string language) => WithMain(language, (window, view, model) =>
    {
        var problems = new List<string>();
        void Check(string page, bool sidebar = false)
        {
            MainTourAvalonia.Settle(window);
            window.FocusManager!.Focus(null);
            Note(page, [.. Walk(window).Where(s => sidebar || s.Place is not ("MainView#" or "ScrollViewer#NavScroll"))], problems);
        }

        Check("Sidebar", sidebar: true);
        MainTourAvalonia.Visit(window, view, model, page => Check(page));

        // The wizard keeps Tab inside, from the control it takes the focus to.
        for (var step = 0; step < MainViewModel.SetupStepKeys.Count; step++)
        {
            model.ShowSetup(step);
            MainTourAvalonia.Settle(window);
            var stops = Walk(window);
            // Read from its first control: a step keeps the focus on Next, and Tab comes round to Skip.
            var first = Math.Max(0, stops.FindIndex(s => s.Kind == "Button#SkipButton"));
            Note("Setup " + step, [.. stops.Skip(first), .. stops.Take(first)], problems);
            problems.AddRange(stops.Where(s => s.Place is not ("SetupWizard#Setup" or "ScrollViewer#LookGallery") && !s.Place.StartsWith("MigrationCard", StringComparison.Ordinal))
                .Select(s => $"Setup {step}: left the wizard: {s}"));
        }

        Assert.True(problems.Count == 0, string.Join('\n', problems));
    });

    [Fact]
    public void A_deck_a_match_and_the_setup_take_the_focus_and_give_it_back() => WithMain(Loc.English, (window, view, model) =>
    {
        Control? Focused()
        {
            MainTourAvalonia.Settle(window);
            return window.FocusManager!.GetFocusedElement() as Control;
        }

        List<Button> Rows<T>()
        {
            MainTourAvalonia.Settle(window);
            return [.. view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.DataContext is T).DistinctBy(b => b.DataContext)];
        }

        view.ShowPage("Standard");
        MainTourAvalonia.Settle(window);
        var deck = model.DeckFamiliesShown[0].Key;
        Assert.True(Rows<HomeDeck>()[0].Focus(NavigationMethod.Tab));
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Assert.True(model.DeckOpen);
        Assert.Equal("BackButton", Focused()?.Name);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(model.DeckOpen);
        Assert.Equal(deck, (Focused()?.DataContext as HomeDeck)?.Key);

        view.ShowPage("History");
        // The second game of the list: the focus comes back to it, not to the list's first.
        var card = Rows<LibraryCard>()[1];
        var game = ((LibraryCard)card.DataContext!).HistoryKey!;
        var frame = Assert.IsType<ScrollViewer>(view.FindControl<ScrollViewer>("PageMatch"));
        Assert.Null(frame.Content);
        Assert.True(card.Focus(NavigationMethod.Tab));
        MainTourAvalonia.Wait(window, model.OpenMatchPageAsync(game));
        var details = Assert.IsType<MatchView>(frame.Content);
        Assert.Same(model.MatchPage, details.DataContext);
        Assert.True(Focused() is { Name: "BackButton" or "MatchDetails" });
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal(game, (Focused()?.DataContext as LibraryCard)?.HistoryKey);

        // The wizard's opener takes the focus back; a player who had none lands on the page's sidebar button.
        view.ShowPage("Arena");
        var opener = view.GetVisualDescendants().OfType<Button>().First(b => b.Name == "FeedbackButton");
        Assert.True(opener.Focus(NavigationMethod.Tab));
        model.ShowSetup(0);
        Assert.Equal("SkipButton", Focused()?.Name);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.False(model.SetupOpen);
        Assert.Same(opener, Focused());
        window.FocusManager!.Focus(null);
        model.ShowSetup(0);
        Assert.Equal("SkipButton", Focused()?.Name);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal("NavArena", Focused()?.Name);
    });

    [Fact]
    public void The_theme_gallery_is_one_tab_stop_with_arrows_inside() => WithMain(Loc.English, (window, view, model) =>
    {
        view.ShowPage("Settings");
        view.ShowSettingsTab("Appearance");
        MainTourAvalonia.Settle(window);
        window.FocusManager!.Focus(null);
        Assert.Single(Walk(window), s => model.Themes.Any(t => t.Name == s.Name));
        var tiles = view.GetVisualDescendants().OfType<Button>().Where(b => b is { DataContext: ThemeChoice, IsEffectivelyVisible: true }).ToList();
        Assert.True(tiles[0].Focus(NavigationMethod.Tab));
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        Assert.True(tiles[1].IsFocused);
        window.KeyPressQwerty(PhysicalKey.ArrowLeft, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        var below = Assert.Single(tiles, t => t.IsFocused);
        Assert.True(below.TranslatePoint(default, tiles[0])!.Value.Y > 0);
    });

    internal static void WithMain(string language, Action<Window, MainView, MainViewModel> check, string? home = null) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        try
        {
            MainTourAvalonia.WithMain(language, new Size(1260, 840), 1, check, home);
        }
        finally
        {
            Application.Current!.Styles.Remove(theme);
        }
    });

    private void Note(string page, List<TabStop> stops, List<string> problems)
    {
        output.WriteLine($"=== {page}: {stops.Count}\n  " + string.Join("\n  ", stops));
        problems.AddRange(KeyboardWalk.Problems(stops).Select(p => page + ": " + p));
    }

    /// <summary>Tab pressed from where the focus is until it comes back to a control it has been on.</summary>
    internal static List<TabStop> Walk(Window window)
    {
        var found = new List<Control>();
        var stops = new List<TabStop>();
        while (found.Count < 400)
        {
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            if (window.FocusManager!.GetFocusedElement() is not Control at || found.Contains(at))
            {
                break;
            }

            found.Add(at);
            stops.Add(Stop(at, window));
        }

        return stops;
    }

    private static TabStop Stop(Control control, Window window)
    {
        // Where it stands on its page, whatever the page is scrolled to: the focus scrolls it into view.
        var box = new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window)!.Value);
        foreach (var scroller in control.GetVisualAncestors().OfType<ScrollViewer>())
        {
            box = box.Translate(scroller.Offset);
        }

        var name = ControlAutomationPeer.CreatePeerForElement(control).GetName();
        var ring = control is TextBox or ComboBox || AdornerLayer.GetAdornerLayer(control)?.Children.Any(a => Equals(AdornerLayer.GetAdornedElement(a), control)) == true;
        return new TabStop($"{control.GetType().Name}{(control.Name is { Length: > 0 } id ? "#" + id : string.Empty)}", name, box.Left, box.Top, box.Right, box.Bottom, ring, Place(control));
    }

    private static string Place(Control control)
    {
        foreach (var at in control.GetVisualAncestors().OfType<Control>())
        {
            if (at is UserControl or ScrollViewer { Name.Length: > 0 } || at.Name is "Sidebar" or "TopBar")
            {
                return at.Name is "Sidebar" or "TopBar" ? at.Name : at.GetType().Name + "#" + at.Name;
            }
        }

        return "window";
    }
}
