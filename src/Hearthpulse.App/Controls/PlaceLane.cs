using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Hearthpulse.App.Main;
using Hearthpulse.App.Overlay;

namespace Hearthpulse.App.Controls;

/// <summary>
/// The games that ended on one place: a bar as long as their share, their heroes standing on it, the latest first
/// (<see cref="PlaceLaneGeometry"/>). A hero opens its game. Same as the Avalonia PlaceLane.
/// </summary>
public sealed class PlaceLane : HoverStrip
{
    public static readonly DependencyProperty PlaceProperty = DependencyProperty.Register(
        nameof(Place), typeof(BgPlaceRow), typeof(PlaceLane),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));

    /// <summary>Takes the key of the game whose hero was clicked.</summary>
    public static readonly DependencyProperty OpenGameProperty = DependencyProperty.Register(
        nameof(OpenGame), typeof(ICommand), typeof(PlaceLane), new PropertyMetadata(null));

    private readonly TokenArt _art;
    private double _room;
    private int _pressed = -1;

    public PlaceLane() => _art = new(this, cardId => Games.Any(g => g.HeroCardId == cardId));

    public BgPlaceRow? Place { get => (BgPlaceRow?)GetValue(PlaceProperty); set => SetValue(PlaceProperty, value); }

    public ICommand? OpenGame { get => (ICommand?)GetValue(OpenGameProperty); set => SetValue(OpenGameProperty, value); }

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

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Cursor = At(e) >= 0 ? Cursors.Hand : null;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _pressed = At(e);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_pressed >= 0 && _pressed == At(e))
        {
            e.Handled = Open(_pressed);
        }

        _pressed = -1;
    }

    private int At(MouseEventArgs e) => Layout.IndexAt(e.GetPosition(this).X, 1);

    protected override void DrawUnder(DrawingContext dc)
    {
        var radius = ItemHeight / 2;
        dc.DrawRoundedRectangle(TryFindResource(Place is { Top: true } ? "PositiveSoft" : "Surface3") as Brush, null,
            new Rect(0, (ActualHeight - ItemHeight) / 2, Length, ItemHeight), radius, radius);
    }

    protected override void Draw(DrawingContext dc, int index, double x, double y, double scale)
    {
        var radius = ItemHeight * scale / 2;
        Brush? fill;
        if (_art.Of(Games[index].HeroCardId) is { } art)
        {
            fill = new ImageBrush(art) { Stretch = Stretch.UniformToFill };
            fill.Freeze();
        }
        else
        {
            fill = TryFindResource("Surface4") as Brush;
        }

        dc.DrawEllipse(fill, null, new Point(x + radius, y + radius), radius, radius);
    }
}
