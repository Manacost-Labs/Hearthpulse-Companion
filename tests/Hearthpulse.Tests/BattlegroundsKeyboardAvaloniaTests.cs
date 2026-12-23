using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Hearthpulse.Core.Localization;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Pages;

namespace Hearthpulse.Tests;

/// <summary>The Avalonia twin of <c>BattlegroundsKeyboardTests</c> (Hearthpulse.Presentation.Tests), with real key presses and clicks.</summary>
[Collection(nameof(GlobalLanguage))]
public sealed class BattlegroundsKeyboardAvaloniaTests
{
    [Theory]
    [InlineData(HomeScenes.Board, Loc.Russian, 1 + 1)]
    [InlineData(HomeScenes.NewPlayer, Loc.English, 0)]
    public void The_page_reads_in_order_with_one_stop_a_lane(string scene, string language, int strips) => OnPage(scene, language, (window, _, _) =>
    {
        var stops = KeyboardOrderAvaloniaTests.Walk(window);
        var problems = KeyboardWalk.Problems(stops);
        Assert.True(problems.Count == 0, string.Join('\n', problems));
        // The stage's board and the one place with games; an empty lane is no stop.
        Assert.Equal(strips, stops.Count(s => s.Kind == "Stop"));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_hero_on_a_lane_opens_its_game_and_back_returns_here(bool click) => OnPage(HomeScenes.Board, Loc.English, (window, view, model) =>
    {
        var lane = view.GetVisualDescendants().OfType<PlaceLane>().Single(l => l.Place?.Count > 0);
        var games = lane.Place!.Games;
        Assert.Equal(2, games.Count);
        lane.BringIntoView();
        MainTourAvalonia.Settle(window);
        if (click)
        {
            var at = lane.TranslatePoint(new Point(lane.Layout.LeftOf(1, 1) + (lane.ItemHeight / 2), lane.Bounds.Height / 2), window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
        }
        else
        {
            Assert.True(lane.GetVisualChildren().OfType<Control>().Single(c => c is { Focusable: true, IsVisible: true }).Focus(NavigationMethod.Tab));
            window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
            Assert.Equal(games[1].Spoken, AutomationProperties.GetName(Assert.IsAssignableFrom<Control>(window.FocusManager!.GetFocusedElement())));
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        }

        MainTourAvalonia.Settle(window);
        Assert.True(model.MatchOpen);
        // The second newest game of the five.
        Assert.Equal((Loc.F("Match.View.Position", 2, 5), Loc.T("Match.View.BackBattlegrounds")), (model.MatchPage.GamePosition, model.MatchPage.BackText));
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        MainTourAvalonia.Settle(window);
        Assert.Equal("Battlegrounds", view.CurrentPage);
    });

    private static void OnPage(string scene, string language, Action<Window, MainView, MainViewModel> check) => KeyboardOrderAvaloniaTests.WithMain(language, (window, view, model) =>
    {
        view.ShowPage("Battlegrounds");
        MainTourAvalonia.Settle(window);
        Assert.Single(view.GetVisualDescendants().OfType<BattlegroundsPage>());
        check(window, view, model);
    }, scene);
}
