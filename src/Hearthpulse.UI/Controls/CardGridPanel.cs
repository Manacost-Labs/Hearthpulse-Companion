using System.Collections.Specialized;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// Items panel for a grid of equal cells inside a scrolling page, for lists of thousands (the Collection page's card
/// browser; the twin of the WPF panel of the same name): as many columns as <see cref="ItemWidth"/> fits, sharing the
/// width evenly, each row <see cref="ItemHeight"/> tall. It builds the cells of the rows near what the page shows in the
/// layout pass, a screen of rows above and below at background priority in short time slices, and lets go of the cells
/// more than two screens away, so the cells alive (and their card images) stay those of a few screens however long the
/// list. The room of every row is kept, so the page scrolls and measures as with the whole grid built. What the page
/// shows comes from the layout's effective viewport. The cells are data shown, not controls to focus: a list changed in
/// any way is built again.
/// </summary>
public sealed class CardGridPanel : VirtualizingPanel
{
    public static readonly StyledProperty<double> ItemWidthProperty = AvaloniaProperty.Register<CardGridPanel, double>(nameof(ItemWidth), 160);

    public static readonly StyledProperty<double> ItemHeightProperty = AvaloniaProperty.Register<CardGridPanel, double>(nameof(ItemHeight), 240);

    /// <summary>
    /// A card render for an <see cref="Image"/> of a cell: handed on to <see cref="CardRender"/> once the image has stayed
    /// in the window for <see cref="CardDelay"/>, so the cells a fast scroll builds and drops again download nothing.
    /// </summary>
    public static readonly AttachedProperty<string?> CardProperty = AvaloniaProperty.RegisterAttached<CardGridPanel, Image, string?>("Card");

    private static readonly AttachedProperty<DispatcherTimer?> CardTimerProperty =
        AvaloniaProperty.RegisterAttached<CardGridPanel, Image, DispatcherTimer?>("CardTimer");

    private static readonly TimeSpan CardDelay = TimeSpan.FromMilliseconds(120);

    /// <summary>Rows built past each edge of the viewport in the layout pass itself.</summary>
    private const int Spare = 1;

    /// <summary>Time one background turn of the dispatcher spends building cells: input waits for about this long.</summary>
    private const int BuildSliceMs = 12;

    /// <summary>The cell of every item, by item index; null where it is not built.</summary>
    private readonly List<Control?> _cells = [];

    /// <summary>What the page shows, in the panel's coordinates; empty until the first layout tells, and while hidden.</summary>
    private Rect _viewport;
    private int _columns = 1;
    private bool _aheadQueued;

    static CardGridPanel()
    {
        AffectsMeasure<CardGridPanel>(ItemWidthProperty, ItemHeightProperty);
        CardProperty.Changed.AddClassHandler<Image>(OnCardChanged);
    }

    public CardGridPanel()
    {
        EffectiveViewportChanged += OnEffectiveViewportChanged;
    }

    public double ItemWidth
    {
        get => GetValue(ItemWidthProperty);
        set => SetValue(ItemWidthProperty, value);
    }

    public double ItemHeight
    {
        get => GetValue(ItemHeightProperty);
        set => SetValue(ItemHeightProperty, value);
    }

    public static string? GetCard(Image image) => image.GetValue(CardProperty);

    public static void SetCard(Image image, string? value) => image.SetValue(CardProperty, value);

    /// <summary>The cells built now (a test checks that they stay a few screens' worth).</summary>
    internal int Built => _cells.Count(c => c is not null);

    protected override Size MeasureOverride(Size availableSize)
    {
        SyncCells();
        var count = _cells.Count;
        var width = double.IsInfinity(availableSize.Width) ? ItemWidth * 4 : availableSize.Width;
        _columns = Math.Max(1, (int)Math.Floor(width / ItemWidth));
        if (count == 0)
        {
            return default;
        }

        var rows = Rows(count);
        var (keepFirst, keepLast) = Around(rows, Screens(rows) * 2);
        for (var index = 0; index < count; index++)
        {
            if (_cells[index] is not null && (index < keepFirst * _columns || index > ((keepLast + 1) * _columns) - 1))
            {
                Drop(index);
            }
        }

        // Before the first layout the viewport is unknown: the first row is enough. The layout pass that places the panel
        // reports the viewport and measures again, so no frame shows the cells missing.
        var (first, last) = _viewport.Height > 0 ? Around(rows, Spare) : (0, 0);
        for (var index = first * _columns; index <= Math.Min(count - 1, ((last + 1) * _columns) - 1); index++)
        {
            Realize(index);
        }

        var cell = new Size(width / _columns, ItemHeight);
        foreach (var built in _cells)
        {
            built?.Measure(cell);
        }

        QueueAheadBuild();
        return new Size(width, rows * ItemHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var cellWidth = finalSize.Width / _columns;
        for (var index = 0; index < _cells.Count; index++)
        {
            _cells[index]?.Arrange(new Rect((index % _columns) * cellWidth, (index / _columns) * ItemHeight, cellWidth, ItemHeight));
        }

        return finalSize;
    }

    protected override void OnItemsControlChanged(ItemsControl? oldValue)
    {
        base.OnItemsControlChanged(oldValue);
        if (ItemsControl is null)
        {
            // Taken off its list: the list has let the cells go and takes the children away itself.
            _cells.Clear();
            return;
        }

        Clear();
    }

    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(items, e);
        Clear();
        InvalidateMeasure();
    }

    /// <summary>A cell that may not be built yet: it is built and the page scrolls to its row.</summary>
    protected override Control? ScrollIntoView(int index)
    {
        SyncCells();
        if (index < 0 || index >= _cells.Count)
        {
            return null;
        }

        if (_cells[index] is null)
        {
            Realize(index);
            InvalidateMeasure();
        }

        this.BringIntoView(new Rect(0, (index / _columns) * ItemHeight, Bounds.Width, ItemHeight));
        return _cells[index];
    }

    protected override Control? ContainerFromIndex(int index) => index >= 0 && index < _cells.Count ? _cells[index] : null;

    protected override int IndexFromContainer(Control container) => _cells.IndexOf(container);

    protected override IEnumerable<Control>? GetRealizedContainers() => _cells.OfType<Control>();

    /// <summary>The cells take no focus: the arrow keys have nothing to move to.</summary>
    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap) => null;

    private int Rows(int count) => (count + _columns - 1) / _columns;

    /// <summary>The rows the viewport shows; (0, -1) while the viewport is unknown or the grid is out of sight.</summary>
    private (int First, int Last) Shown(int rows)
    {
        if (rows == 0 || _viewport.Height <= 0)
        {
            return (0, -1);
        }

        var first = Math.Max(0, (int)Math.Floor(_viewport.Top / ItemHeight));
        var last = Math.Min(rows - 1, (int)Math.Ceiling(_viewport.Bottom / ItemHeight) - 1);
        return first > last ? (0, -1) : (first, last);
    }

    /// <summary>The rows the viewport shows: at least one.</summary>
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

    /// <summary>The first cell of the rows a screen above and below the shown ones that is not built, or -1.</summary>
    private int FirstMissing()
    {
        var rows = Rows(_cells.Count);
        var (first, last) = Around(rows, Screens(rows));
        for (var index = first * _columns; index <= Math.Min(_cells.Count - 1, ((last + 1) * _columns) - 1); index++)
        {
            if (_cells[index] is null)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Builds the cells of <see cref="FirstMissing"/>'s rows that do not exist yet at background priority, below input.</summary>
    private void QueueAheadBuild()
    {
        if (_aheadQueued || FirstMissing() < 0)
        {
            return;
        }

        _aheadQueued = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _aheadQueued = false;
                // A hidden page builds nothing: it carries on when it is measured again.
                if (!IsEffectivelyVisible || _cells.Count != Items.Count)
                {
                    return;
                }

                var slice = Stopwatch.StartNew();
                for (var index = FirstMissing(); index >= 0 && slice.ElapsedMilliseconds < BuildSliceMs; index = FirstMissing())
                {
                    Realize(index);
                }

                InvalidateMeasure();
            },
            DispatcherPriority.Background);
    }

    /// <summary>Makes the cell table as long as the list; a list that changed behind the panel's back starts over.</summary>
    private void SyncCells()
    {
        var count = Items.Count;
        if (_cells.Count == count)
        {
            return;
        }

        Clear();
        _cells.AddRange(Enumerable.Repeat<Control?>(null, count));
    }

    private void Clear()
    {
        for (var index = 0; index < _cells.Count; index++)
        {
            Drop(index);
        }

        _cells.Clear();
    }

    private void Drop(int index)
    {
        if (_cells[index] is { } cell)
        {
            RemoveInternalChild(cell);
            ItemContainerGenerator?.ClearItemContainer(cell);
            _cells[index] = null;
        }
    }

    private void Realize(int index)
    {
        if (_cells[index] is not null || ItemContainerGenerator is not { } generator)
        {
            return;
        }

        var item = Items[index];
        var cell = generator.NeedsContainer(item, index, out var recycleKey)
            ? generator.CreateContainer(item, index, recycleKey)
            : (Control)item!;
        generator.PrepareItemContainer(cell, item, index);

        // In list order among the children, whenever it is built: a screen reader reads the children in their order.
        var place = 0;
        for (var before = 0; before < index; before++)
        {
            place += _cells[before] is null ? 0 : 1;
        }

        InsertInternalChild(place, cell);
        generator.ItemContainerPrepared(cell, item, index);
        _cells[index] = cell;
    }

    private void OnEffectiveViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        _viewport = e.EffectiveViewport;
        if (_cells.Count > 0)
        {
            InvalidateMeasure();
        }
    }

    private static void OnCardChanged(Image image, AvaloniaPropertyChangedEventArgs e)
    {
        if (image.GetValue(CardTimerProperty) is not { } timer)
        {
            timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = CardDelay };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                // A cell the grid let go of in the meantime asks for nothing.
                if (image.IsAttachedToVisualTree())
                {
                    CardRender.SetCard(image, GetCard(image));
                }
            };
            // Taken out of the window before its turn (another page), or put back: asked for then.
            image.DetachedFromVisualTree += (_, _) => timer.Stop();
            image.AttachedToVisualTree += (_, _) =>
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
