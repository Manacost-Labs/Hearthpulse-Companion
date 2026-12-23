using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Hearthpulse.App.Controls;

/// <summary>
/// A row of equal items one element draws in one pass (<see cref="Hearthpulse.App.Overlay.BoardStrip"/>,
/// <see cref="CardStrip"/>), instead of an element with a tooltip and a preview for each: a list of games shows dozens.
/// The item under the pointer opens its card beside it with <see cref="Caption"/> on the preview's plate. A row that does
/// not fit is drawn smaller. The keyboard: HoverStrip.Keyboard.cs, the lift: HoverStrip.Lift.cs. Same as the Avalonia HoverStrip.
/// </summary>
public abstract partial class HoverStrip : FrameworkElement
{
    /// <summary>The height of an item, whole.</summary>
    public static readonly DependencyProperty ItemHeightProperty = DependencyProperty.Register(
        nameof(ItemHeight), typeof(double), typeof(HoverStrip),
        new FrameworkPropertyMetadata(92.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The room between two items; below zero they overlap.</summary>
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(HoverStrip),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Holds the hovered item's place for the preview; made on the first hover.</summary>
    private FrameworkElement? _spot;
    private int _hovered = -1;
    private bool _shown;

    protected HoverStrip() => RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

    public double ItemHeight { get => (double)GetValue(ItemHeightProperty); set => SetValue(ItemHeightProperty, value); }

    public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

    internal abstract StripLayout Layout { get; }

    /// <summary>The Battlegrounds render of a card is previewed, not its Constructed one.</summary>
    protected virtual bool Battlegrounds => false;

    protected abstract void Draw(DrawingContext dc, int index, double x, double y, double scale);

    protected abstract string CardIdOf(int index);

    protected abstract string Caption(int index);

    /// <summary>The item has a card, or words alone, to open beside it.</summary>
    protected virtual bool HasCard(int index) => CardIdOf(index).Length > 0;

    /// <summary>Opens what the item stands for; false when that is the row's (its button).</summary>
    protected virtual bool Open(int index) => false;

    /// <summary>What lies under the items, drawn with the page.</summary>
    protected virtual void DrawUnder(DrawingContext dc)
    {
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var layout = Layout;
        return layout.Count == 0 ? default : new(layout.Width * layout.ScaleIn(availableSize.Width), ItemHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        PlaceSpot(finalSize.Width);
        PlaceStop(finalSize.Width);
        return finalSize;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var layout = Layout;
        if (layout.Count == 0 || ActualWidth <= 0)
        {
            return;
        }

        // The whole row takes the pointer, not only what is painted.
        drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        DrawUnder(drawingContext);
        if (!_shown)
        {
            // Home brings a dozen rows at once, 10-20 ms each to draw for the first time: the page comes first, then row by row.
            _shown = true;
            _ = Dispatcher.InvokeAsync(InvalidateVisual, DispatcherPriority.Background);
            return;
        }

        var scale = layout.ScaleIn(ActualWidth);
        for (var i = 0; i < layout.Count; i++)
        {
            DrawLifted(drawingContext, i, layout.LeftOf(i, scale), (ActualHeight - (ItemHeight * scale)) / 2, scale);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var layout = Layout;
        Hover(layout.IndexAt(e.GetPosition(this).X, layout.ScaleIn(ActualWidth)));
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Hover(-1);
    }

    /// <summary>The item the pointer is on now, -1 for none.</summary>
    internal void Hover(int index)
    {
        if (index == _hovered)
        {
            return;
        }

        _hovered = index;
        Lift(index);
        if (CardPreviewHost.For(this) is not { } host)
        {
            return;
        }

        if (index < 0 || !HasCard(index))
        {
            if (_spot is not null)
            {
                host.HideSoon(_spot);
            }

            return;
        }

        if (_spot is null)
        {
            _spot = new FrameworkElement { IsHitTestVisible = false };
            CardPreview.SetPlacement(_spot, CardPreviewPlacement.Adjacent);
            AddPart(_spot);
        }

        PlaceSpot(ActualWidth);
        CardPreview.SetBattlegrounds(_spot, Battlegrounds);
        CardPreview.SetCaption(_spot, Caption(index));
        CardPreview.SetCardId(_spot, CardIdOf(index));
        host.Show(_spot);
    }

    private void PlaceSpot(double width)
    {
        if (_spot is null || _hovered < 0)
        {
            return;
        }

        var layout = Layout;
        var scale = layout.ScaleIn(width);
        var place = new Rect(layout.LeftOf(_hovered, scale), 0, layout.ItemWidth * scale, ItemHeight);
        _spot.Measure(place.Size);
        _spot.Arrange(place);
    }
}
