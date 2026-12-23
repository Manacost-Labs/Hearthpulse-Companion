using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Hearthpulse.App.Behaviors;

namespace Hearthpulse.App.Controls;

/// <summary>
/// The strip on the keyboard: one Tab stop over the current item, Left / Right / Home / End between the items. An item is
/// drawn, not an element, so a <see cref="Stop"/> stands in for it: it carries the focus ring, the item's name and its
/// place in the row, and opens the item's card as the pointer does (Esc puts it away). In a row that opens a page Enter
/// and Space open it, as a click on the item does. In a list the page sets <c>TabNavigation="None"</c> and brings the focus by
/// its own arrows (<see cref="ItemStop"/>).
/// </summary>
public abstract partial class HoverStrip
{
    private readonly List<UIElement> _parts = [];
    private Stop? _stop;

    /// <summary>Takes the focus of the next arrow: a screen reader reads an element that gains the focus, not a new name.</summary>
    private Stop? _spare;
    private int _current;

    /// <summary>The items the keyboard walks; empty frames are none.</summary>
    protected abstract int ItemCount { get; }

    /// <summary>An item in words.</summary>
    protected abstract string Spoken(int index);

    /// <summary>The items changed: the stop goes back to the first of them.</summary>
    protected static void OnItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((HoverStrip)d).OnItemsChanged();

    protected void OnItemsChanged()
    {
        _current = 0;
        Settle();
        if (ItemCount > 0)
        {
            _stop ??= NewStop();
            SetWords(_stop);
        }

        _stop?.Visibility = ItemCount > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || _stop is null || Keyboard.Modifiers != ModifierKeys.None)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            // With no card open Esc stays the page's.
            e.Handled = _hovered >= 0;
            Hover(-1);
        }
        else if (e.Key is Key.Enter or Key.Space && Open(_current))
        {
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Space && Row is { } row)
        {
            e.Handled = true;
            // The page that opens gives the focus back to the row.
            row.Focus();
            if (row.Command?.CanExecute(row.CommandParameter) == true)
            {
                row.Command.Execute(row.CommandParameter);
            }
        }
        else if (ListNavigation.Target(_current, RovingFocus.ToNavKey(e.Key), ItemCount, ListNavigationOptions.Horizontal, static _ => true) is >= 0 and var target)
        {
            e.Handled = true;
            Go(target);
        }
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        Hover(_current);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Hover(-1);
    }

    private ButtonBase? Row
    {
        get
        {
            var parent = VisualTreeHelper.GetParent(this);
            while (parent is not null and not ButtonBase)
            {
                parent = VisualTreeHelper.GetParent(parent);
            }

            return parent as ButtonBase;
        }
    }

    /// <summary>
    /// The first or the last item, made the current one, for a list that keeps one Tab stop (History): its own arrows bring the
    /// focus here. Null: nothing drawn.
    /// </summary>
    internal FrameworkElement? ItemStop(bool last)
    {
        if (ItemCount == 0)
        {
            return null;
        }

        Go(last ? ItemCount - 1 : 0, focus: false);
        return _stop;
    }

    /// <summary>In that list: whether <paramref name="key"/> stays with the strip; at its ends the arrows go on past it.</summary>
    internal bool Keeps(Key key) => key switch
    {
        Key.Left => _current > 0,
        Key.Right => _current < ItemCount - 1,
        Key.Escape => _hovered >= 0,
        _ => key is Key.Enter or Key.Space or Key.Home or Key.End,
    };

    private void Go(int index, bool focus = true)
    {
        if (index == _current || _stop is not { } left)
        {
            return;
        }

        _current = index;
        _stop = _spare ?? NewStop();
        _spare = left;
        SetWords(_stop);
        _stop.Visibility = Visibility.Visible;
        PlaceStop(ActualWidth);
        if (focus)
        {
            _stop.Focus();
        }

        left.Visibility = Visibility.Collapsed;
    }

    private Stop NewStop()
    {
        var stop = new Stop { Focusable = true, IsHitTestVisible = false };
        stop.SetResourceReference(FocusVisualStyleProperty, "FocusRing");
        AddPart(stop);
        return stop;
    }

    private void SetWords(Stop stop)
    {
        AutomationProperties.SetName(stop, Spoken(_current));
        AutomationProperties.SetPositionInSet(stop, _current + 1);
        AutomationProperties.SetSizeOfSet(stop, ItemCount);
    }

    private void PlaceStop(double width)
    {
        if (_stop is null || _current >= ItemCount)
        {
            return;
        }

        var layout = Layout;
        var scale = layout.ScaleIn(width);
        var height = ItemHeight * scale;
        var place = new Rect(layout.LeftOf(_current, scale), (ItemHeight - height) / 2, layout.ItemWidth * scale, height);
        _stop.Measure(place.Size);
        _stop.Arrange(place);
    }

    private void AddPart(UIElement part)
    {
        _parts.Add(part);
        AddVisualChild(part);
    }

    protected override int VisualChildrenCount => _parts.Count;

    protected override Visual GetVisualChild(int index) => _parts[index];

    /// <summary>A list named by <c>AutomationProperties.Name</c>.</summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this, AutomationControlType.List);

    private sealed class Stop : FrameworkElement
    {
        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this, AutomationControlType.ListItem);
    }

    private sealed class Peer(FrameworkElement owner, AutomationControlType type) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => type;

        protected override string GetClassNameCore() => Owner.GetType().Name;
    }
}
