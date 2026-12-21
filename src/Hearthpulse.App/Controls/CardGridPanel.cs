using System.Collections.Specialized;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Controls;

/// <summary>
/// Items panel for a grid of equal cells inside a scrolling page, for lists of thousands (the Collection page's card
/// browser): as many columns as <see cref="ItemWidth"/> fits, sharing the width evenly, each row <see cref="ItemHeight"/>
/// tall. It builds the cells of the rows near what the page's ScrollViewer shows in the layout pass, a screen of rows
/// above and below at background priority in short time slices, and lets go of the cells more than two screens away, so
/// the cells alive (and their card images) stay those of a few screens however long the list. The room of every row is
/// kept, so the page scrolls and measures as with the whole grid built. Twin of the Avalonia panel of the same name.
/// </summary>
public sealed class CardGridPanel : VirtualizingPanel
{
    public static readonly DependencyProperty ItemWidthProperty = DependencyProperty.Register(
        nameof(ItemWidth), typeof(double), typeof(CardGridPanel), new FrameworkPropertyMetadata(160.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register(
        nameof(ItemHeight), typeof(double), typeof(CardGridPanel), new FrameworkPropertyMetadata(240.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>
    /// A card render for an <see cref="Image"/> of a cell: handed on to <see cref="CardRender"/> once the image has stayed
    /// in the window for <see cref="CardDelay"/>, so the cells a fast scroll builds and drops again download nothing.
    /// </summary>
    public static readonly DependencyProperty CardProperty = DependencyProperty.RegisterAttached(
        "Card", typeof(string), typeof(CardGridPanel), new PropertyMetadata(null, OnCardChanged));

    private static readonly DependencyProperty CardTimerProperty = DependencyProperty.RegisterAttached(
        "CardTimer", typeof(DispatcherTimer), typeof(CardGridPanel));

    private static readonly TimeSpan CardDelay = TimeSpan.FromMilliseconds(120);

    /// <summary>Rows built past each edge of the page's viewport in the layout pass itself.</summary>
    private const int Spare = 1;

    /// <summary>Time one background turn of the dispatcher spends building cells: input waits for about this long.</summary>
    private const int BuildSliceMs = 12;

    private ScrollViewer? _page;
    private int _columns = 1;
    private bool _aheadQueued;

    /// <summary>Arranged since it was attached or its list was replaced: only then does it know where it stands on the page.</summary>
    private bool _placed;

    public CardGridPanel()
    {
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    public double ItemWidth
    {
        get => (double)GetValue(ItemWidthProperty);
        set => SetValue(ItemWidthProperty, value);
    }

    public double ItemHeight
    {
        get => (double)GetValue(ItemHeightProperty);
        set => SetValue(ItemHeightProperty, value);
    }

    public static string? GetCard(DependencyObject d) => (string?)d.GetValue(CardProperty);

    public static void SetCard(DependencyObject d, string? value) => d.SetValue(CardProperty, value);

    /// <summary>The cells built now (a test checks that they stay a few screens' worth).</summary>
    internal int Built => InternalChildren.Count;

    protected override Size MeasureOverride(Size availableSize)
    {
        var children = InternalChildren; // creates the generator
        var count = ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;
        var width = double.IsInfinity(availableSize.Width) ? ItemWidth * 4 : availableSize.Width;
        _columns = Math.Max(1, (int)Math.Floor(width / ItemWidth));
        if (count == 0 || ItemContainerGenerator is null)
        {
            CleanUp(0, -1);
            return default;
        }

        Attach();
        var rows = Rows(count);
        // Not placed yet: the first row is enough. The arrange that follows measures again, in the same layout pass, with
        // the panel's real place on the page, so no frame shows the cells missing.
        var (first, last) = _placed ? Around(rows, Spare) : (0, 0);
        var (keepFirst, keepLast) = _placed ? Around(rows, Screens(rows) * 2) : (0, 0);
        CleanUp(keepFirst * _columns, ((keepLast + 1) * _columns) - 1);
        Realize(first * _columns, Math.Min(count, (last + 1) * _columns) - 1);
        var cell = new Size(width / _columns, ItemHeight);
        foreach (UIElement child in children)
        {
            child.Measure(cell);
        }

        if (_placed)
        {
            QueueAheadBuild();
        }

        return new Size(width, rows * ItemHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var generator = ItemContainerGenerator;
        var children = InternalChildren;
        var cellWidth = finalSize.Width / _columns;
        for (var i = 0; i < children.Count; i++)
        {
            var index = generator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));
            children[i].Arrange(new Rect((index % _columns) * cellWidth, (index / _columns) * ItemHeight, cellWidth, ItemHeight));
        }

        if (!_placed)
        {
            _placed = true;
            InvalidateMeasure();
        }

        return finalSize;
    }

    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        base.OnItemsChanged(sender, args);
        switch (args.Action)
        {
            case NotifyCollectionChangedAction.Remove:
            case NotifyCollectionChangedAction.Replace:
            case NotifyCollectionChangedAction.Move:
                RemoveInternalChildRange(args.Position.Index, args.ItemUICount);
                break;
            case NotifyCollectionChangedAction.Reset:
                RemoveInternalChildRange(0, InternalChildren.Count);
                _placed = false;
                break;
        }
    }

    /// <summary>ScrollIntoView reaches a cell that is not built: scroll the page to its row.</summary>
    protected override void BringIndexIntoView(int index)
    {
        if (_page is null || !_page.IsAncestorOf(this))
        {
            return;
        }

        var top = TransformToAncestor(_page).Transform(new Point(0, (index / _columns) * ItemHeight)).Y;
        if (top < 0)
        {
            _page.ScrollToVerticalOffset(_page.VerticalOffset + top);
        }
        else if (top + ItemHeight > _page.ViewportHeight)
        {
            _page.ScrollToVerticalOffset(_page.VerticalOffset + top + ItemHeight - _page.ViewportHeight);
        }
    }

    private int Rows(int count) => (count + _columns - 1) / _columns;

    /// <summary>The rows the page shows; (0, -1) while none (the grid above or below what the page shows).</summary>
    private (int First, int Last) Shown(int rows)
    {
        // Before a page is first arranged its viewport is unknown: the window's height from the panel's top.
        var window = Window.GetWindow(this);
        var viewport = _page is { ViewportHeight: > 0 } page ? page.ViewportHeight
            : window is { ActualHeight: > 0 } ? window.ActualHeight
            : SystemParameters.PrimaryScreenHeight;
        var top = _page is not null && _page.IsAncestorOf(this) ? TransformToAncestor(_page).Transform(default).Y : 0;
        var first = Math.Max(0, (int)Math.Floor(-top / ItemHeight));
        var last = Math.Min(rows - 1, (int)Math.Ceiling((viewport - top) / ItemHeight) - 1);
        return first > last ? (0, -1) : (first, last);
    }

    /// <summary>The rows the page shows: at least one.</summary>
    private int Screens(int rows)
    {
        var (first, last) = Shown(rows);
        return Math.Max(1, last - first + 1);
    }

    /// <summary>The shown rows and <paramref name="extra"/> rows on each side; (0, -1) while none is shown.</summary>
    private (int First, int Last) Around(int rows, int extra)
    {
        var (first, last) = Shown(rows);
        return last < first ? (0, -1) : (Math.Max(0, first - extra), Math.Min(rows - 1, last + extra));
    }

    /// <summary>Builds the cells of a screen of rows above and below that do not exist yet, at background priority.</summary>
    private void QueueAheadBuild()
    {
        if (_aheadQueued || FirstMissing() < 0)
        {
            return;
        }

        _aheadQueued = true;
        _ = Dispatcher.InvokeAsync(() =>
        {
            _aheadQueued = false;
            // A hidden page builds nothing: it carries on when it is measured again.
            if (!IsVisible)
            {
                return;
            }

            var slice = Stopwatch.StartNew();
            for (var index = FirstMissing(); index >= 0 && slice.ElapsedMilliseconds < BuildSliceMs; index = FirstMissing())
            {
                Realize(index, index);
            }

            // Measure again: it places the new cells and queues the next ones.
            InvalidateMeasure();
        }, DispatcherPriority.Background);
    }

    /// <summary>The first cell of the rows a screen above and below the shown ones that is not built, or -1.</summary>
    private int FirstMissing()
    {
        var count = ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;
        if (count == 0)
        {
            return -1;
        }

        var rows = Rows(count);
        var (first, last) = Around(rows, Screens(rows));
        for (var index = first * _columns; index <= Math.Min(count - 1, ((last + 1) * _columns) - 1); index++)
        {
            if (ItemContainerGenerator.GeneratorPositionFromIndex(index).Offset != 0)
            {
                return index;
            }
        }

        return -1;
    }

    private void Realize(int first, int last)
    {
        if (first > last)
        {
            return;
        }

        var generator = ItemContainerGenerator;
        var children = InternalChildren;
        var start = generator.GeneratorPositionFromIndex(first);
        var childIndex = start.Offset == 0 ? start.Index : start.Index + 1;
        using (generator.StartAt(start, GeneratorDirection.Forward, allowStartAtRealizedItem: true))
        {
            for (var index = first; index <= last; index++, childIndex++)
            {
                if (generator.GenerateNext(out var isNew) is not UIElement child)
                {
                    break;
                }

                if (isNew)
                {
                    if (childIndex >= children.Count)
                    {
                        AddInternalChild(child);
                    }
                    else
                    {
                        InsertInternalChild(childIndex, child);
                    }

                    generator.PrepareItemContainer(child);
                }
            }
        }
    }

    /// <summary>Drops the cells outside <paramref name="first"/>..<paramref name="last"/>.</summary>
    private void CleanUp(int first, int last)
    {
        var generator = ItemContainerGenerator;
        var children = InternalChildren;
        for (var i = children.Count - 1; i >= 0; i--)
        {
            var position = new GeneratorPosition(i, 0);
            var index = generator.IndexFromGeneratorPosition(position);
            if (index < first || index > last)
            {
                generator.Remove(position, 1);
                RemoveInternalChildRange(i, 1);
            }
        }
    }

    private void Attach()
    {
        if (_page is not null)
        {
            return;
        }

        for (var parent = VisualTreeHelper.GetParent(this); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is ScrollViewer page)
            {
                _page = page;
                _placed = false;
                page.ScrollChanged += OnPageScrolled;
                return;
            }
        }
    }

    private void Detach()
    {
        if (_page is not null)
        {
            _page.ScrollChanged -= OnPageScrolled;
            _page = null;
        }
    }

    private void OnPageScrolled(object sender, ScrollChangedEventArgs e)
    {
        // Inner scroll viewers' events bubble here too; a hidden tab's grid has nothing to show.
        if (e.OriginalSource == _page && IsVisible && e.VerticalChange != 0)
        {
            InvalidateMeasure();
        }
    }

    private static void OnCardChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Image image)
        {
            return;
        }

        if (image.GetValue(CardTimerProperty) is not DispatcherTimer timer)
        {
            timer = new DispatcherTimer(DispatcherPriority.Background, image.Dispatcher) { Interval = CardDelay };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                // A cell the grid let go of in the meantime asks for nothing.
                if (PresentationSource.FromVisual(image) is not null)
                {
                    CardRender.SetCard(image, GetCard(image));
                }
            };
            // Taken out of the window before its turn (another page), or put back: asked for then.
            image.Unloaded += (_, _) => timer.Stop();
            image.Loaded += (_, _) =>
            {
                if (!Equals(CardRender.GetCard(image), GetCard(image)))
                {
                    timer.Start();
                }
            };
            image.SetValue(CardTimerProperty, timer);
        }

        timer.Stop();
        CardRender.SetCard(image, null);
        if (e.NewValue is string { Length: > 0 })
        {
            timer.Start();
        }
    }
}
