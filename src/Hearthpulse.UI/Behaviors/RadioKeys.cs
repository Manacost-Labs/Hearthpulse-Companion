using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Hearthpulse.UI.Behaviors;

/// <summary>
/// The keyboard of a radio group (segments, tabs, page lists), set by their styles as <c>b:RadioKeys.Arrows</c>: the group
/// is one Tab stop (<see cref="RadioStops.StopOf"/>) and the arrows move inside it. A group is the radio buttons of one
/// name in one panel, or, made from an item template, in one items panel.
/// </summary>
public static class RadioKeys
{
    public static readonly AttachedProperty<RadioArrows> ArrowsProperty =
        AvaloniaProperty.RegisterAttached<RadioButton, RadioArrows>("Arrows", typeof(RadioKeys));

    static RadioKeys()
    {
        ArrowsProperty.Changed.AddClassHandler<RadioButton>(OnArrowsChanged);
        ToggleButton.IsCheckedProperty.Changed.AddClassHandler<RadioButton>(OnUsableChanged);
        InputElement.IsEffectivelyEnabledProperty.Changed.AddClassHandler<RadioButton>(OnUsableChanged);
        InputElement.IsFocusedProperty.Changed.AddClassHandler<RadioButton>(OnUsableChanged);
        Visual.IsVisibleProperty.Changed.AddClassHandler<RadioButton>(OnUsableChanged);
    }

    public static RadioArrows GetArrows(RadioButton element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(ArrowsProperty);
    }

    public static void SetArrows(RadioButton element, RadioArrows value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(ArrowsProperty, value);
    }

    private static void OnArrowsChanged(RadioButton button, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.GetOldValue<RadioArrows>() != RadioArrows.None)
        {
            return;
        }

        button.Loaded += (sender, _) => UpdateStop((RadioButton)sender!);
        button.KeyDown += OnKeyDown;
        UpdateStop(button);
    }

    private static void OnUsableChanged(RadioButton button, AvaloniaPropertyChangedEventArgs e)
    {
        if (GetArrows(button) != RadioArrows.None)
        {
            UpdateStop(button);
        }
    }

    private static void UpdateStop(RadioButton button)
    {
        var group = GroupOf(button);
        // A page not shown now keeps its choice as the stop: showing it changes no button's own properties.
        var stop = RadioStops.StopOf(group.Count, i => group[i] is { IsVisible: true, IsEffectivelyEnabled: true, Focusable: true }, i => group[i].IsFocused, i => group[i].IsChecked == true);
        for (var i = 0; i < group.Count; i++)
        {
            group[i].IsTabStop = stop < 0 || i == stop;
        }
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        var button = (RadioButton)sender!;
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || !RovingFocus.Move(button, GroupOf(button), e.Key, RadioStops.Keys))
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
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent, button));
        if (button.Command is { } command && command.CanExecute(button.CommandParameter))
        {
            command.Execute(button.CommandParameter);
        }
    }

    private static List<RadioButton> GroupOf(RadioButton button)
    {
        var parent = button.GetVisualParent();
        var templated = parent is ContentPresenter;
        if ((templated ? parent!.GetVisualParent() : parent) is not Panel panel)
        {
            return [button];
        }

        return [.. panel.Children
            .Select(child => templated ? (child as ContentPresenter)?.Child : child)
            .OfType<RadioButton>()
            .Where(b => GetArrows(b) != RadioArrows.None && string.Equals(b.GroupName ?? string.Empty, button.GroupName ?? string.Empty, StringComparison.Ordinal))];
    }
}
