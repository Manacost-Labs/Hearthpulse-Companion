using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>The Avalonia twin of <c>HomeKeyboardTests</c> (Hearthpulse.Presentation.Tests), with real key presses.</summary>
[Collection(nameof(GlobalLanguage))]
public sealed class HomeKeyboardAvaloniaTests
{
    [Theory]
    [InlineData(HomeScenes.Board, Loc.Russian, 5 + 1)]
    [InlineData(HomeScenes.Cards, Loc.English, 3 + 1)]
    [InlineData(HomeScenes.NewPlayer, Loc.Russian, 0)]
    public void Home_reads_in_order_with_one_stop_a_strip(string scene, string language, int strips) => WithHome(scene, language, (window, _, _) =>
    {
        var stops = KeyboardOrderAvaloniaTests.Walk(window);
        var problems = KeyboardWalk.Problems(stops);
        Assert.True(problems.Count == 0, string.Join('\n', problems));
        Assert.Equal(strips, stops.Count(s => s.Kind == "Stop"));
    });

    [Fact]
    public void The_arrows_walk_the_tokens_of_a_board() => WithHome(HomeScenes.Board, Loc.English, (window, view, _) =>
    {
        var board = view.GetVisualDescendants().OfType<BoardStrip>().First(b => b is { IsEffectivelyVisible: true, Minions.Count: > 0 });
        var minions = board.Minions!;
        Assert.Contains("attack 46, health 52", minions[0].Spoken, StringComparison.Ordinal);
        Assert.True(Stop(board).Focus(NavigationMethod.Tab));
        foreach (var (key, index) in new[]
                 {
                     (PhysicalKey.ArrowLeft, 0), (PhysicalKey.ArrowRight, 1), (PhysicalKey.ArrowRight, 2), (PhysicalKey.End, 6), (PhysicalKey.ArrowRight, 6),
                     (PhysicalKey.ArrowLeft, 5), (PhysicalKey.Home, 0),
                 })
        {
            window.KeyPressQwerty(key, RawInputModifiers.None);
            var focused = Assert.IsAssignableFrom<Control>(window.FocusManager!.GetFocusedElement());
            Assert.Same(Stop(board), focused);
            Assert.Equal((minions[index].Spoken, index + 1, 7), (AutomationProperties.GetName(focused), AutomationProperties.GetPositionInSet(focused), AutomationProperties.GetSizeOfSet(focused)));
        }

        var list = ControlAutomationPeer.CreatePeerForElement(board);
        Assert.Equal(AutomationControlType.List, list.GetAutomationControlType());
        Assert.Equal(AutomationControlType.ListItem, Assert.Single(list.GetChildren(), c => c.IsControlElement()).GetAutomationControlType());
    });

    [Theory]
    [InlineData(PhysicalKey.Enter)]
    [InlineData(PhysicalKey.Space)]
    public void A_match_opened_on_home_gives_the_focus_back_to_its_row(PhysicalKey key) => WithHome(HomeScenes.Board, Loc.English, (window, view, model) =>
    {
        // Not the first game: the focus comes back to the row, not to the top of the list.
        var row = view.GetVisualDescendants().OfType<Button>().Where(b => b.DataContext is HomeGameRow).DistinctBy(b => b.DataContext).ElementAt(2);
        var game = ((HomeGameRow)row.DataContext!).Key;

        // On a card of its table: the row opens, as by a click there.
        Assert.True(Stop(row.GetVisualDescendants().OfType<HoverStrip>().First(s => s.IsEffectivelyVisible)).Focus(NavigationMethod.Tab));
        window.KeyPressQwerty(key, RawInputModifiers.None);
        MainTourAvalonia.Settle(window);
        Assert.True(model.MatchOpen);
        Assert.Equal(("History", Loc.T("Match.View.BackHome")), (view.CurrentPage, model.MatchPage.BackText));
        Assert.Equal("BackButton", Focused(window)?.Name);

        // The games are read again meanwhile: the rows are new ones.
        MainTourAvalonia.Wait(window, model.RefreshAsync());
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        MainTourAvalonia.Settle(window);
        Assert.Equal("Overview", view.CurrentPage);
        Assert.Equal(game, (Assert.IsType<Button>(Focused(window)).DataContext as HomeGameRow)?.Key);

        // Opened in History, a match goes back there.
        view.ShowPage("History");
        MainTourAvalonia.Wait(window, model.OpenMatchPageAsync(game));
        Assert.Equal(Loc.T("Match.View.Back"), model.MatchPage.BackText);
        Assert.True(model.GoBack("History"));
        Assert.Equal("History", view.CurrentPage);
    });

    private static Control Stop(HoverStrip strip) => strip.GetVisualChildren().OfType<Control>().Single(c => c is { Focusable: true, IsVisible: true });

    private static Control? Focused(Window window) => window.FocusManager!.GetFocusedElement() as Control;

    private static void WithHome(string scene, string language, Action<Window, MainView, MainViewModel> check) => KeyboardOrderAvaloniaTests.WithMain(language, (window, view, model) =>
    {
        MainTourAvalonia.Settle(window);
        check(window, view, model);
    }, scene);
}
