using Avalonia;
using Avalonia.Media;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Main.Home;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// A Battlegrounds board in one row: up to seven minions, each drawn as <see cref="MinionToken"/> draws it
/// (<see cref="TokenPainter"/>), by one control. <see cref="EmptySlots"/> frames stand in for a board that is still to
/// come. Same as the WPF BoardStrip.
/// </summary>
public sealed class BoardStrip : HoverStrip
{
    public static readonly StyledProperty<IReadOnlyList<StripMinion>?> MinionsProperty = AvaloniaProperty.Register<BoardStrip, IReadOnlyList<StripMinion>?>(nameof(Minions));

    public static readonly StyledProperty<int> EmptySlotsProperty = AvaloniaProperty.Register<BoardStrip, int>(nameof(EmptySlots));

    static BoardStrip()
    {
        AffectsMeasure<BoardStrip>(MinionsProperty, EmptySlotsProperty);
        AffectsRender<BoardStrip>(MinionsProperty, EmptySlotsProperty);
        MinionsProperty.Changed.AddClassHandler<BoardStrip>((strip, _) => strip.OnItemsChanged());
    }

    private readonly TokenPainter _painter;

    public BoardStrip() => _painter = new(this, cardId => Shown.Any(m => m.Face.CardId == cardId));

    public IReadOnlyList<StripMinion>? Minions { get => GetValue(MinionsProperty); set => SetValue(MinionsProperty, value); }

    public int EmptySlots { get => GetValue(EmptySlotsProperty); set => SetValue(EmptySlotsProperty, value); }

    private IReadOnlyList<StripMinion> Shown => Minions ?? [];

    internal override StripLayout Layout => new(Shown.Count > 0 ? Shown.Count : EmptySlots, ItemHeight * TokenGeometry.Width / TokenGeometry.Height, Gap);

    protected override bool Battlegrounds => true;

    protected override string CardIdOf(int index) => index < Shown.Count ? Shown[index].Face.CardId : string.Empty;

    protected override string Caption(int index) => Shown[index].Tip;

    protected override int ItemCount => Shown.Count;

    protected override string Spoken(int index) => Shown[index].Spoken;

    protected override void Draw(DrawingContext context, int index, double x, double y, double scale)
    {
        var height = ItemHeight * scale;
        if (index < Shown.Count)
        {
            _painter.Draw(context, Shown[index].Face, x, y, height / TokenGeometry.Height, TokenGeometry.StripZoomOf(height));
        }
        else
        {
            context.DrawImage(TokenEffects.Frame, new Rect(x, y, height * TokenGeometry.Width / TokenGeometry.Height, height));
        }
    }
}
