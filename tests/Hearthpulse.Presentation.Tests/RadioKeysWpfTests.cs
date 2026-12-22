using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The segments and page lists of the WPF theme under the keyboard (<c>RadioKeys</c>, docs/ui-behaviors.md): one Tab stop
/// at the choice made, arrows inside, Enter as Space. The Avalonia twin is <c>RadioKeysTests</c> in Hearthpulse.Tests.
/// </summary>
public sealed class RadioKeysWpfTests
{
    [Fact]
    public void Segments_are_one_tab_stop_and_an_arrow_picks_the_next() => WithGroup("Segment", (buttons, commands) =>
    {
        Assert.Equal([1], Stops(buttons));
        Assert.True(buttons[1].Focus());

        // The third takes no focus: the arrow steps over it. The ends stop.
        Press(buttons[1], Key.Right);
        Assert.Equal((3, "3"), (Checked(buttons), string.Join(',', commands)));
        Assert.True(buttons[3].IsFocused);
        Assert.Equal([3], Stops(buttons));
        Press(buttons[3], Key.Right);
        Press(buttons[3], Key.Home);
        Assert.Equal((0, "3,0"), (Checked(buttons), string.Join(',', commands)));
    });

    [Fact]
    public void Page_list_moves_the_focus_and_opens_only_on_enter() => WithGroup("NavItem", (buttons, commands) =>
    {
        Assert.Equal([1], Stops(buttons));
        Assert.True(buttons[1].Focus());
        Press(buttons[1], Key.Down);
        Assert.True(buttons[3].IsFocused);
        Assert.Equal((1, 0), (Checked(buttons), commands.Count));
        Assert.Equal([3], Stops(buttons));
        Press(buttons[3], Key.Enter);
        Assert.Equal((3, "3"), (Checked(buttons), string.Join(',', commands)));
    });

    private static void WithGroup(string style, Action<List<RadioButton>, List<string>> check) => WpfThread.RunThemed(() =>
    {
        var commands = new List<string>();
        var command = new Hearthpulse.App.Infrastructure.RelayCommand(p => commands.Add((string)p!));
        var panel = new StackPanel();
        for (var i = 0; i < 4; i++)
        {
            panel.Children.Add(new RadioButton
            {
                Content = $"Choice {i}", GroupName = "Test", IsChecked = i == 1, IsEnabled = i != 2, Command = command, CommandParameter = $"{i}",
                Style = (Style)Application.Current.FindResource(style),
            });
        }

        var window = new Window { Content = panel, Width = 300, Height = 300, Left = -20000, Top = -20000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            window.Show();
            Pump();
            check([.. panel.Children.OfType<RadioButton>()], commands);
        }
        finally
        {
            window.Close();
        }
    });

    private static IEnumerable<int> Stops(List<RadioButton> buttons) => Enumerable.Range(0, buttons.Count).Where(i => buttons[i].IsTabStop);

    private static int Checked(List<RadioButton> buttons) => buttons.FindIndex(b => b.IsChecked == true);

    private static void Press(UIElement on, Key key)
    {
        on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on), 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
        Pump();
    }

    private static void Pump() => System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(static () => { }, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
}
