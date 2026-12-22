using Avalonia;
using Avalonia.Controls;
using Hearthpulse.Core;

namespace Hearthpulse.UI.Overlay;

/// <summary>What every card list under a control shares: its look, short rows, the side it stands at, the height it has. Same as the WPF CardList.</summary>
public static class CardList
{
    /// <summary>The look the player chose (<see cref="AppSettings.DeckStyle"/>).</summary>
    public static readonly AttachedProperty<DeckStyle> LookProperty = AvaloniaProperty.RegisterAttached<Control, DeckStyle>("Look", typeof(CardList), DeckStyle.List, inherits: true);

    /// <summary>Short rows without art (WPF: <c>MovablePanel.Compact</c>).</summary>
    public static readonly AttachedProperty<bool> CompactProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Compact", typeof(CardList), inherits: true);

    /// <summary>The list is at the screen's left edge, so its capsules are round on the right.</summary>
    public static readonly AttachedProperty<bool> LeftProperty = AvaloniaProperty.RegisterAttached<Control, bool>("Left", typeof(CardList), inherits: true);

    /// <summary>The height the rows under a <see cref="RowScroll"/> have to stand in.</summary>
    internal static readonly AttachedProperty<double> RoomProperty =
        AvaloniaProperty.RegisterAttached<Control, double>("Room", typeof(CardList), double.PositiveInfinity, inherits: true);

    public static DeckStyle GetLook(Control c) => c.GetValue(LookProperty);

    public static void SetLook(Control c, DeckStyle value) => c.SetValue(LookProperty, value);

    public static bool GetCompact(Control c) => c.GetValue(CompactProperty);

    public static void SetCompact(Control c, bool value) => c.SetValue(CompactProperty, value);

    public static bool GetLeft(Control c) => c.GetValue(LeftProperty);

    public static void SetLeft(Control c, bool value) => c.SetValue(LeftProperty, value);
}

/// <summary>The scroll box of a card list: tells the rows how much height they have before they ask for more. Same as the WPF RowScroll.</summary>
public sealed class RowScroll : ScrollViewer
{
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    protected override Size MeasureOverride(Size availableSize)
    {
        SetValue(CardList.RoomProperty, availableSize.Height);
        return base.MeasureOverride(availableSize);
    }
}

/// <summary>
/// The rows of a card list one under another, all of one height: the look's own, or less when a long deck would not fit
/// (<see cref="CardRowLayout.Fit"/>). Same as the WPF RowStack.
/// </summary>
public sealed class RowStack : Panel
{
    static RowStack() => AffectsMeasure<RowStack>(CardList.LookProperty, CardList.CompactProperty, CardList.RoomProperty);

    /// <summary>The height of the rows as last laid out.</summary>
    internal double RowHeight { get; private set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        var look = CardList.GetLook(this);
        RowHeight = CardRowLayout.Fit(look, CardList.GetCompact(this), Children.Count, GetValue(CardList.RoomProperty));
        var width = 0d;
        foreach (var child in Children)
        {
            child.Measure(new Size(availableSize.Width, RowHeight));
            width = Math.Max(width, child.DesiredSize.Width);
        }

        return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, Children.Count * (RowHeight + CardRowLayout.Gap(look)));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var step = RowHeight + CardRowLayout.Gap(CardList.GetLook(this));
        var y = 0d;
        foreach (var child in Children)
        {
            child.Arrange(new Rect(0, y, finalSize.Width, RowHeight));
            y += step;
        }

        return finalSize;
    }
}
