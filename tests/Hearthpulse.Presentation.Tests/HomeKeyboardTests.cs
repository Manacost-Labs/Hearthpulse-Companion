using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Main;
using Hearthpulse.App.Main.Home;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// Home on the keyboard in the WPF main window (docs/home-table.md): the Tab order in each of its states, a row of tokens
/// or cards as one stop with arrows inside, and the way back from a match. The Avalonia twin is
/// <c>HomeKeyboardAvaloniaTests</c> in Hearthpulse.Tests.
/// </summary>
public sealed class HomeKeyboardTests
{
    private static readonly Size Window = new(1260, 840);

    [Theory]
    [InlineData(HomeScenes.Board, Loc.Russian, 5 + 1)]
    [InlineData(HomeScenes.Cards, Loc.English, 3 + 1)]
    [InlineData(HomeScenes.NewPlayer, Loc.Russian, 0)]
    public void Home_reads_in_order_with_one_stop_a_strip(string scene, string language, int strips) => MainTour.WithMain(language, Window, 1, (window, _) =>
    {
        MainTour.Pump();
        var stops = KeyboardOrderTests.Walk(window);
        var problems = KeyboardWalk.Problems(stops);
        Assert.True(problems.Count == 0, string.Join('\n', problems));
        Assert.Equal(strips, stops.Count(s => s.Kind == "Stop"));
    }, scene);

    [Fact]
    public void The_arrows_walk_the_tokens_of_a_board() => MainTour.WithMain(Loc.English, Window, 1, (window, _) =>
    {
        MainTour.Pump();
        var board = Visuals(window).OfType<BoardStrip>().First(b => b is { IsVisible: true, Minions.Count: > 0 });
        var minions = board.Minions!;
        string Current() => KeyboardOrderTests.Walk(window).First(s => s.Kind == "Stop").Name;
        Assert.Equal(minions[0].Spoken, Current());
        Assert.Contains("attack 46, health 52", minions[0].Spoken, StringComparison.Ordinal);
        foreach (var (key, index) in new[] { (Key.Left, 0), (Key.Right, 1), (Key.Right, 2), (Key.End, 6), (Key.Right, 6), (Key.Left, 5), (Key.Home, 0) })
        {
            Assert.True(Press(window, board, key));
            Assert.Equal(minions[index].Spoken, Current());
        }
    }, HomeScenes.Board);

    [Fact]
    public void A_match_opened_on_home_gives_the_focus_back_to_its_row() => MainTour.WithMain(Loc.English, Window, 1, (window, model) =>
    {
        MainTour.Pump();
        // Not the first game: the focus comes back to the row, not to the top of the list.
        var row = Visuals(window).OfType<Button>().Where(b => b.DataContext is HomeGameRow).DistinctBy(b => b.DataContext).ElementAt(2);
        var game = ((HomeGameRow)row.DataContext).Key;

        // By Enter on a card of its table: the row opens, as by a click there.
        FocusManager.SetFocusedElement(window, row);
        Assert.True(Press(window, Visuals(row).OfType<HoverStrip>().First(s => s.IsVisible), Key.Enter));
        MainTour.Pump();
        Assert.True(model.MatchOpen);
        Assert.Equal(("History", Loc.T("Match.View.BackHome")), (window.CurrentPage, model.MatchPage.BackText));
        Assert.Equal("BackButton", (Focused(window) as FrameworkElement)?.Name);

        // The games are read again meanwhile: the rows are new ones.
        MainTour.Wait(model.RefreshAsync());
        Assert.True(model.GoBack("History"));
        MainTour.Pump();
        Assert.Equal("Overview", window.CurrentPage);
        Assert.Equal(game, ((Focused(window) as FrameworkElement)?.DataContext as HomeGameRow)?.Key);

        // Opened in History, a match goes back there.
        window.ShowPage("History");
        MainTour.Wait(model.OpenMatchPageAsync(game));
        Assert.Equal(Loc.T("Match.View.Back"), model.MatchPage.BackText);
        Assert.True(model.GoBack("History"));
        Assert.Equal("History", window.CurrentPage);
    }, HomeScenes.Board);

    private static object? Focused(Window window) => FocusManager.GetFocusedElement(window);

    private static bool Press(Window window, UIElement on, Key key)
    {
        var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
        on.RaiseEvent(press);
        MainTour.Pump();
        return press.Handled;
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
}
