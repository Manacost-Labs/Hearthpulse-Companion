using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Media.Imaging;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// A row of equal items one control draws in one pass (<see cref="Hearthpulse.UI.Overlay.BoardStrip"/>,
/// <see cref="CardStrip"/>), instead of a control with a tooltip and a preview for each: a list of games shows dozens.
/// The item under the pointer opens its card beside it with <see cref="Caption"/> on the preview's plate. A row that does
/// not fit is drawn smaller. The keyboard: HoverStrip.Keyboard.cs, the lift: HoverStrip.Lift.cs. Same as the WPF HoverStrip.
/// </summary>
public abstract partial class HoverStrip : Control
{
    /// <summary>The height of an item, whole.</summary>
    public static readonly StyledProperty<double> ItemHeightProperty = AvaloniaProperty.Register<HoverStrip, double>(nameof(ItemHeight), 92);

    /// <summary>The room between two items; below zero they overlap.</summary>
    public static readonly StyledProperty<double> GapProperty = AvaloniaProperty.Register<HoverStrip, double>(nameof(Gap));

    /// <summary>Holds the hovered item's place for the preview; made on the first hover.</summary>
    private Control? _spot;
    private int _hovered = -1;
    private bool _shown;

    static HoverStrip()
    {
        AffectsMeasure<HoverStrip>(ItemHeightProperty, GapProperty);
        AffectsRender<HoverStrip>(ItemHeightProperty, GapProperty);
    }

    protected HoverStrip() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

    public double ItemHeight { get => GetValue(ItemHeightProperty); set => SetValue(ItemHeightProperty, value); }

    public double Gap { get => GetValue(GapProperty); set => SetValue(GapProperty, value); }

    internal abstract StripLayout Layout { get; }

    /// <summary>The Battlegrounds render of a card is previewed, not its Constructed one.</summary>
    protected virtual bool Battlegrounds => false;

    protected abstract void Draw(DrawingContext context, int index, double x, double y, double scale);

    protected abstract string CardIdOf(int index);

    protected abstract string Caption(int index);

    /// <summary>The item has a card, or words alone, to open beside it.</summary>
    protected virtual bool HasCard(int index) => CardIdOf(index).Length > 0;

    /// <summary>Opens what the item stands for; false when that is the row's (its button).</summary>
    protected virtual bool Open(int index) => false;

    /// <summary>What lies under the items, drawn with the page.</summary>
    protected virtual void DrawUnder(DrawingContext context)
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

    public override void Render(DrawingContext context)
    {
        var layout = Layout;
        if (layout.Count == 0 || Bounds.Width <= 0)
        {
            return;
        }

        // The whole row takes the pointer, not only what is painted.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        DrawUnder(context);
        if (!_shown)
        {
            // Home brings a dozen rows at once, 10-20 ms each to draw for the first time: the page comes first, then row by row.
            _shown = true;
            Dispatcher.UIThread.Post(InvalidateVisual, DispatcherPriority.Background);
            return;
        }

        var scale = layout.ScaleIn(Bounds.Width);
        for (var i = 0; i < layout.Count; i++)
        {
            DrawLifted(context, i, layout.LeftOf(i, scale), (Bounds.Height - (ItemHeight * scale)) / 2, scale);
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var layout = Layout;
        Hover(layout.IndexAt(e.GetPosition(this).X, layout.ScaleIn(Bounds.Width)));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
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
            _spot = new Control { IsHitTestVisible = false };
            CardPreview.SetPlacement(_spot, CardPreviewPlacement.Adjacent);
            AutomationProperties.SetAccessibilityView(_spot, AccessibilityView.Raw);
            AddPart(_spot);
        }

        PlaceSpot(Bounds.Width);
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
