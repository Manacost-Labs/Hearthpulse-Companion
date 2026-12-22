using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Hearthpulse.App.Behaviors;

/// <summary>
/// The keyboard of a radio group (segments, tabs, page lists), set by their styles as <c>b:RadioKeys.Arrows</c>: the group
/// is one Tab stop (<see cref="RadioStops.StopOf"/>) and the arrows move inside it. A group is the radio buttons of one
/// name in one panel, or, made from an item template, in one items panel.
/// </summary>
public static class RadioKeys
{
    public static readonly DependencyProperty ArrowsProperty = DependencyProperty.RegisterAttached(
        "Arrows", typeof(RadioArrows), typeof(RadioKeys), new PropertyMetadata(RadioArrows.None, OnArrowsChanged));

    public static RadioArrows GetArrows(DependencyObject element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return (RadioArrows)element.GetValue(ArrowsProperty);
    }

    public static void SetArrows(DependencyObject element, RadioArrows value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ArrowsProperty, value);
    }

    private static void OnArrowsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not RadioButton button || (RadioArrows)e.OldValue != RadioArrows.None)
        {
            return;
        }

        button.Loaded += OnGroupChanged;
        button.Checked += OnGroupChanged;
        button.Unchecked += OnGroupChanged;
        button.GotFocus += OnGroupChanged;
        button.LostFocus += OnGroupChanged;
        button.IsEnabledChanged += OnUsableChanged;
        button.IsVisibleChanged += OnUsableChanged;
        button.KeyDown += OnKeyDown;
    }

    private static void OnGroupChanged(object sender, RoutedEventArgs e) => UpdateStop((RadioButton)sender);

    private static void OnUsableChanged(object sender, DependencyPropertyChangedEventArgs e) => UpdateStop((RadioButton)sender);

    private static void UpdateStop(RadioButton button)
    {
        var group = GroupOf(button);
        var stop = RadioStops.StopOf(group.Count, i => RovingFocus.IsUsable(group[i]), i => group[i].IsFocused, i => group[i].IsChecked == true);
        for (var i = 0; i < group.Count; i++)
        {
            // With none to stop at (the page is hidden) every button stays a stop until the page is shown.
            group[i].IsTabStop = stop < 0 || i == stop;
        }
    }

    private static void OnKeyDown(object sender, KeyEventArgs e)
    {
        var button = (RadioButton)sender;
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.None || !RovingFocus.Move(button, GroupOf(button), e.Key, RadioStops.Keys))
        {
            return;
        }

        e.Handled = true;
        if (GetArrows(button) == RadioArrows.Pick && GroupOf(button).Find(b => b.IsFocused) is { IsChecked: not true } next)
        {
            Click(next);
        }
    }

    /// <summary>As a click does it: the choice, the Click event, the command.</summary>
    private static void Click(RadioButton button)
    {
        button.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, button));
        if (button.Command is { } command && command.CanExecute(button.CommandParameter))
        {
            command.Execute(button.CommandParameter);
        }
    }

    private static List<RadioButton> GroupOf(RadioButton button)
    {
        var parent = VisualTreeHelper.GetParent(button);
        var templated = parent is ContentPresenter;
        if ((templated ? VisualTreeHelper.GetParent(parent!) : parent) is not Panel panel)
        {
            return [button];
        }

        return [.. panel.Children.Cast<UIElement>()
            .Select(child => templated && VisualTreeHelper.GetChildrenCount(child) > 0 ? VisualTreeHelper.GetChild(child, 0) : child)
            .OfType<RadioButton>()
            .Where(b => GetArrows(b) != RadioArrows.None && string.Equals(b.GroupName ?? string.Empty, button.GroupName ?? string.Empty, StringComparison.Ordinal))];
    }
}
