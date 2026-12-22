using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Hearthpulse.UI.Behaviors;

namespace Hearthpulse.Tests;

/// <summary>
/// The keyboard of a radio group (docs/ui-behaviors.md): the shared rule of its one Tab stop and the Avalonia adapter
/// with the theme's segments and page lists. The WPF adapter is checked in <c>RadioKeysWpfTests</c>.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class RadioKeysTests
{
    [Theory]
    [InlineData(-1, 2, 2)] // Tab enters at the choice made
    [InlineData(0, 2, 0)] // and leaves from the one with the focus
    [InlineData(-1, -1, 0)] // nothing chosen: the first
    [InlineData(-1, 1, 0)] // the chosen one is disabled
    public void Tab_stops_at_the_focused_then_the_chosen_then_the_first(int focused, int chosen, int expected) =>
        Assert.Equal(expected, RadioStops.StopOf(3, i => i != 1, i => i == focused, i => i == chosen));

    [Fact]
    public void A_hidden_group_has_no_stop() => Assert.Equal(-1, RadioStops.StopOf(3, _ => false, _ => true, _ => true));

    [Fact]
    public void Segments_are_one_tab_stop_and_an_arrow_picks_the_next() => WithGroup("segment", (window, buttons) =>
    {
        Tab(window);
        Assert.True(buttons[1].IsFocused);
        Press(window, PhysicalKey.ArrowRight);
        Assert.True(buttons[3].IsFocused && buttons[3].IsChecked == true);
        Press(window, PhysicalKey.Home);
        Assert.True(buttons[0].IsFocused && buttons[0].IsChecked == true);
        Tab(window);
        Assert.DoesNotContain(buttons, b => b.IsFocused);
    });

    [Fact]
    public void Page_list_moves_the_focus_and_opens_only_on_enter() => WithGroup("nav", (window, buttons) =>
    {
        Tab(window);
        Press(window, PhysicalKey.ArrowDown);
        Assert.True(buttons[3].IsFocused && buttons[1].IsChecked == true);
        Press(window, PhysicalKey.Enter);
        Assert.True(buttons[3].IsChecked);
    });

    private static void WithGroup(string style, Action<Window, List<RadioButton>> check) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        var panel = new StackPanel();
        for (var i = 0; i < 4; i++)
        {
            panel.Children.Add(new RadioButton { Content = $"Choice {i}", GroupName = "Test", IsChecked = i == 1, IsEnabled = i != 2, Classes = { style } });
        }

        var buttons = panel.Children.OfType<RadioButton>().ToList();
        panel.Children.Add(new Button { Content = "After" });
        var window = new Window { Content = panel, Width = 300, Height = 300 };
        try
        {
            window.Show();
            Dispatcher.UIThread.RunJobs();
            check(window, buttons);
        }
        finally
        {
            window.Close();
            Avalonia.Application.Current!.Styles.Remove(theme);
        }
    });

    private static void Tab(Window window) => Press(window, PhysicalKey.Tab);

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }
}
