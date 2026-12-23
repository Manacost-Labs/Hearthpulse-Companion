using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// The games that ended on one place: a bar as long as their share, their heroes standing on it, the latest first
/// (<see cref="PlaceLaneGeometry"/>). A hero opens its game. Same as the WPF PlaceLane.
/// </summary>
public sealed class PlaceLane : HoverStrip
{
    public static readonly StyledProperty<BgPlaceRow?> PlaceProperty = AvaloniaProperty.Register<PlaceLane, BgPlaceRow?>(nameof(Place));

    /// <summary>Takes the key of the game whose hero was clicked.</summary>
    public static readonly StyledProperty<ICommand?> OpenGameProperty = AvaloniaProperty.Register<PlaceLane, ICommand?>(nameof(OpenGame));

    private static readonly Cursor Hand = new(StandardCursorType.Hand);

    static PlaceLane()
    {
        AffectsMeasure<PlaceLane>(PlaceProperty);
        AffectsRender<PlaceLane>(PlaceProperty);
        PlaceProperty.Changed.AddClassHandler<PlaceLane>((lane, _) => lane.OnItemsChanged());
    }

    private readonly TokenArt _art;
    private double _room;
    private int _pressed = -1;

    public PlaceLane() => _art = new(this, cardId => Games.Any(g => g.HeroCardId == cardId));

    public BgPlaceRow? Place { get => GetValue(PlaceProperty); set => SetValue(PlaceProperty, value); }

    public ICommand? OpenGame { get => GetValue(OpenGameProperty); set => SetValue(OpenGameProperty, value); }

    private IReadOnlyList<BgPlaceGame> Games => Place?.Games ?? [];

    /// <summary>The bar's length in the room the page gave.</summary>
    internal double Length => Place is { } place ? PlaceLaneGeometry.Length(place.Count, place.Most, _room, ItemHeight) : 0;

    internal override StripLayout Layout => new(PlaceLaneGeometry.Shown(Games.Count, Length, ItemHeight), ItemHeight, PlaceLaneGeometry.Gap);

    protected override int ItemCount => Layout.Count;

    protected override string CardIdOf(int index) => string.Empty;

    protected override bool HasCard(int index) => true;

    protected override string Caption(int index) => Games[index].Tip;

    protected override string Spoken(int index) => Games[index].Spoken;

    protected override bool Open(int index)
    {
        if (OpenGame is not { } open)
        {
            return false;
        }

        open.Execute(Games[index].Key);
        return true;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var room = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
        if (room != _room)
        {
            var before = ItemCount;
            _room = room;
            if (ItemCount != before)
            {
                OnItemsChanged();
            }
        }

        return new Size(room, ItemHeight);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        Cursor = At(e) >= 0 ? Hand : null;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _pressed = e.GetCurrentPoint(this).Properties.IsLeftButtonPressed ? At(e) : -1;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_pressed >= 0 && _pressed == At(e))
        {
            e.Handled = Open(_pressed);
        }

        _pressed = -1;
    }

    private int At(PointerEventArgs e) => Layout.IndexAt(e.GetPosition(this).X, 1);

    protected override void DrawUnder(DrawingContext context) =>
        context.DrawRectangle(Fill(Place is { Top: true } ? "PositiveSoft" : "Surface3"), null,
            new RoundedRect(new Rect(0, (Bounds.Height - ItemHeight) / 2, Length, ItemHeight), ItemHeight / 2));

    protected override void Draw(DrawingContext context, int index, double x, double y, double scale)
    {
        var side = ItemHeight * scale;
        var place = new Rect(x, y, side, side);
        if (_art.Of(Games[index].HeroCardId) is { } art)
        {
            var crop = Math.Min(art.Size.Width, art.Size.Height);
            using (context.PushClip(new RoundedRect(place, side / 2)))
            {
                context.DrawImage(art, new Rect((art.Size.Width - crop) / 2, (art.Size.Height - crop) / 2, crop, crop), place);
            }
        }
        else
        {
            context.DrawEllipse(Fill("Surface4"), null, place);
        }
    }

    private IBrush? Fill(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;
}
