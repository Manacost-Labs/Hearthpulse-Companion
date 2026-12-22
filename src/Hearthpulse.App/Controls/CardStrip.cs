using System.Windows;
using System.Windows.Media;
using Hearthpulse.App.Main.Home;
using Hearthpulse.App.Overlay;

namespace Hearthpulse.App.Controls;

/// <summary>
/// A row of cards one element draws: each the card's art in a 52 x 68 tile with its mana gem over the corner. For the cards
/// played in a game and a deck's own. Same as the Avalonia CardStrip.
/// </summary>
public sealed class CardStrip : HoverStrip
{
    public static readonly DependencyProperty CardsProperty = DependencyProperty.Register(
        nameof(Cards), typeof(IReadOnlyList<StripCard>), typeof(CardStrip),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));

    private readonly TokenArt _art;

    public CardStrip() => _art = new(this, cardId => Shown.Any(c => c.CardId == cardId));

    public IReadOnlyList<StripCard>? Cards { get => (IReadOnlyList<StripCard>?)GetValue(CardsProperty); set => SetValue(CardsProperty, value); }

    private IReadOnlyList<StripCard> Shown => Cards ?? [];

    internal override StripLayout Layout => CardStripGeometry.Layout(Shown.Count, ItemHeight, Gap);

    protected override string CardIdOf(int index) => Shown[index].CardId;

    protected override string Caption(int index) => string.Empty;

    protected override int ItemCount => Shown.Count;

    protected override string Spoken(int index) => Shown[index].Spoken;

    protected override void Draw(DrawingContext dc, int index, double x, double y, double scale)
    {
        var card = Shown[index];
        var unit = ItemHeight * scale / CardStripGeometry.Height;
        var tile = new Rect(x, y + (CardStripGeometry.Hang * unit), CardStripGeometry.TileWidth * unit, CardStripGeometry.TileHeight * unit);
        Brush fill;
        if (_art.Of(card.CardId) is { } art)
        {
            fill = new ImageBrush(art) { Viewbox = new Rect((1 - CardStripGeometry.ArtShare) / 2, 0, CardStripGeometry.ArtShare, 1), Stretch = Stretch.Fill };
            fill.Freeze();
        }
        else
        {
            fill = TryFindResource("Surface4") as Brush ?? Brushes.Transparent;
        }

        var radius = CardStripGeometry.Radius * unit;
        dc.DrawRoundedRectangle(fill, null, tile, radius, radius);
        ManaCost.Draw(dc, this, card.Cost, x - (CardStripGeometry.Hang * unit), y, CardStripGeometry.Gem * unit);
    }
}
