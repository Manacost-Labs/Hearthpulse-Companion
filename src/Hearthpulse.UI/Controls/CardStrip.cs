using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// A row of cards one control draws: each the card's art in a 52 x 68 tile with its mana gem over the corner. For the cards
/// played in a game and a deck's own. Same as the WPF CardStrip.
/// </summary>
public sealed class CardStrip : HoverStrip
{
    public static readonly StyledProperty<IReadOnlyList<StripCard>?> CardsProperty = AvaloniaProperty.Register<CardStrip, IReadOnlyList<StripCard>?>(nameof(Cards));

    static CardStrip()
    {
        AffectsMeasure<CardStrip>(CardsProperty);
        AffectsRender<CardStrip>(CardsProperty);
        CardsProperty.Changed.AddClassHandler<CardStrip>((strip, _) => strip.OnItemsChanged());
    }

    private readonly TokenArt _art;

    public CardStrip() => _art = new(this, cardId => Shown.Any(c => c.CardId == cardId));

    public IReadOnlyList<StripCard>? Cards { get => GetValue(CardsProperty); set => SetValue(CardsProperty, value); }

    private IReadOnlyList<StripCard> Shown => Cards ?? [];

    internal override StripLayout Layout => CardStripGeometry.Layout(Shown.Count, ItemHeight, Gap);

    protected override string CardIdOf(int index) => Shown[index].CardId;

    protected override string Caption(int index) => string.Empty;

    protected override int ItemCount => Shown.Count;

    protected override string Spoken(int index) => Shown[index].Spoken;

    protected override void Draw(DrawingContext context, int index, double x, double y, double scale)
    {
        var card = Shown[index];
        var unit = ItemHeight * scale / CardStripGeometry.Height;
        var tile = new Rect(x, y + (CardStripGeometry.Hang * unit), CardStripGeometry.TileWidth * unit, CardStripGeometry.TileHeight * unit);
        var radius = (float)(CardStripGeometry.Radius * unit);
        if (_art.Of(card.CardId) is { } art)
        {
            var share = CardStripGeometry.ArtShare;
            using (context.PushClip(new RoundedRect(tile, radius)))
            {
                context.DrawImage(art, new Rect(art.Size.Width * (1 - share) / 2, 0, art.Size.Width * share, art.Size.Height), tile);
            }
        }
        else
        {
            context.DrawRectangle(this.TryFindResource("Surface4", ActualThemeVariant, out var slot) ? slot as IBrush : null, null, new RoundedRect(tile, radius));
        }

        ManaCost.Draw(context, this, card.Cost, x - (CardStripGeometry.Hang * unit), y, CardStripGeometry.Gem * unit);
    }
}
