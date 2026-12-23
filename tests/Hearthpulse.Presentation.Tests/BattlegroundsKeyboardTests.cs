using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Main;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// Battlegrounds on the keyboard in the WPF main window (docs/home-table.md): the Tab order, a place's lane of heroes as
/// one stop with arrows inside, and the way back from the game a hero opened. The Avalonia twin is
/// <c>BattlegroundsKeyboardAvaloniaTests</c> in Hearthpulse.Tests.
/// </summary>
public sealed class BattlegroundsKeyboardTests
{
    private static readonly Size Window = new(1260, 840);

    [Theory]
    [InlineData(HomeScenes.Board, Loc.Russian, 1 + 1)]
    [InlineData(HomeScenes.NewPlayer, Loc.English, 0)]
    public void The_page_reads_in_order_with_one_stop_a_lane(string scene, string language, int strips) => OnPage(scene, language, (window, _) =>
    {
        var stops = KeyboardOrderTests.Walk(window);
        var problems = KeyboardWalk.Problems(stops);
        Assert.True(problems.Count == 0, string.Join('\n', problems));
        // The stage's board and the one place with games; an empty lane is no stop.
        Assert.Equal(strips, stops.Count(s => s.Kind == "Stop"));
    });

    [Fact]
    public void A_hero_on_a_lane_opens_its_game_and_back_returns_here() => OnPage(HomeScenes.Board, Loc.English, (window, model) =>
    {
        var lane = Visuals(window.PageBattlegrounds).OfType<PlaceLane>().Single(l => l.Place?.Count > 0);
        var games = lane.Place!.Games;
        Assert.Equal((2, 2), (games.Count, lane.Layout.Count));

        Press(window, lane, Key.Right);
        Assert.Contains(KeyboardOrderTests.Walk(window), s => s.Kind == "Stop" && s.Name == games[1].Spoken);
        Press(window, lane, Key.Enter);
        Assert.True(model.MatchOpen);
        // The second newest game of the five.
        Assert.Equal((Loc.F("Match.View.Position", 2, 5), Loc.T("Match.View.BackBattlegrounds")), (model.MatchPage.GamePosition, model.MatchPage.BackText));
        Assert.True(model.GoBack("History"));
        MainTour.Pump();
        Assert.Equal("Battlegrounds", window.CurrentPage);
    });

    private static void OnPage(string scene, string language, Action<MainWindow, MainViewModel> check) => MainTour.WithMain(language, Window, 1, (window, model) =>
    {
        window.ShowPage("Battlegrounds");
        MainTour.Pump();
        check(window, model);
    }, scene);

    private static void Press(Window window, UIElement on, Key key)
    {
        var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window)!, 0, key) { RoutedEvent = Keyboard.KeyDownEvent };
        on.RaiseEvent(press);
        MainTour.Pump();
        Assert.True(press.Handled);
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
