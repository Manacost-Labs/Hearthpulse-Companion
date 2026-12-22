using System.Windows;
using System.Windows.Controls;
using Hearthpulse.Core;

namespace Hearthpulse.App.Overlay;

/// <summary>What every card list under an element shares: its look, its width, the side it stands at, the height it has. Same as the Avalonia CardList.</summary>
public static class CardList
{
    /// <summary>The look the player chose (<see cref="AppSettings.DeckStyle"/>).</summary>
    public static readonly DependencyProperty LookProperty = DependencyProperty.RegisterAttached("Look", typeof(DeckStyle), typeof(CardList),
        new FrameworkPropertyMetadata(DeckStyle.List, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The list is at the screen's left edge, so its capsules are round on the right.</summary>
    public static readonly DependencyProperty LeftProperty = DependencyProperty.RegisterAttached("Left", typeof(bool), typeof(CardList),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The height the rows under a <see cref="RowScroll"/> have to stand in.</summary>
    internal static readonly DependencyProperty RoomProperty = DependencyProperty.RegisterAttached("Room", typeof(double), typeof(CardList),
        new FrameworkPropertyMetadata(double.PositiveInfinity, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The width of a list at the screen's edge (<see cref="CardRowLayout.WidthAt"/>).</summary>
    public static readonly DependencyProperty AcrossProperty = DependencyProperty.RegisterAttached("Across", typeof(double), typeof(CardList),
        new FrameworkPropertyMetadata(CardRowLayout.Width, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The list is too narrow for a portrait beside its name (<see cref="CardRowLayout.IsNarrow"/>).</summary>
    public static readonly DependencyProperty NarrowProperty = DependencyProperty.RegisterAttached("Narrow", typeof(bool), typeof(CardList),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    /// <summary>The strip End Turn takes from the rows under a <see cref="RowScroll"/>.</summary>
    internal static readonly DependencyProperty HoleProperty = DependencyProperty.RegisterAttached("Hole", typeof(RowHole), typeof(CardList),
        new FrameworkPropertyMetadata(default(RowHole), FrameworkPropertyMetadataOptions.Inherits));

    public static double GetAcross(DependencyObject d) => (double)d.GetValue(AcrossProperty);

    public static void SetAcross(DependencyObject d, double value)
    {
        d.SetValue(AcrossProperty, value);
        d.SetValue(NarrowProperty, CardRowLayout.IsNarrow(value));
    }

    public static bool GetNarrow(DependencyObject d) => (bool)d.GetValue(NarrowProperty);

    public static void SetNarrow(DependencyObject d, bool value) => d.SetValue(NarrowProperty, value);

    public static DeckStyle GetLook(DependencyObject d) => (DeckStyle)d.GetValue(LookProperty);

    public static void SetLook(DependencyObject d, DeckStyle value) => d.SetValue(LookProperty, value);

    public static bool GetLeft(DependencyObject d) => (bool)d.GetValue(LeftProperty);

    public static void SetLeft(DependencyObject d, bool value) => d.SetValue(LeftProperty, value);
}

/// <summary>The scroll box of a card list: tells the rows how much height they have before they ask for more. Same as the Avalonia RowScroll.</summary>
public sealed class RowScroll : ScrollViewer
{
    protected override Size MeasureOverride(Size constraint)
    {
        SetValue(CardList.RoomProperty, constraint.Height);
        return base.MeasureOverride(constraint);
    }
}

/// <summary>
/// The rows of a card list one under another, all of one height: the look's own, or less when a long deck would not fit
/// (<see cref="CardRowLayout.Fit"/>). Same as the Avalonia RowStack.
/// </summary>
public sealed class RowStack : Panel
{
    private double _row;
    private int _above;

    /// <summary>The height of the rows as last laid out.</summary>
    internal double RowHeight => _row;

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == CardList.LookProperty || e.Property == CardList.RoomProperty || e.Property == CardList.HoleProperty || e.Property == MovablePanel.CompactProperty)
        {
            InvalidateMeasure();
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var look = CardList.GetLook(this);
        (_row, _above, var total) = CardRowLayout.Around(look, MovablePanel.GetCompact(this), InternalChildren.Count,
            (double)GetValue(CardList.RoomProperty), (RowHole)GetValue(CardList.HoleProperty));
        var width = 0d;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(availableSize.Width, _row));
            width = Math.Max(width, child.DesiredSize.Width);
        }

        return new Size(double.IsInfinity(availableSize.Width) ? width : availableSize.Width, total);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var step = _row + CardRowLayout.Gap(CardList.GetLook(this));
        var y = 0d;
        for (var i = 0; i < InternalChildren.Count; i++)
        {
            y = i == _above ? ((RowHole)GetValue(CardList.HoleProperty)).Bottom : y;
            InternalChildren[i].Arrange(new Rect(0, y, finalSize.Width, _row));
            y += step;
        }

        return finalSize;
    }
}
