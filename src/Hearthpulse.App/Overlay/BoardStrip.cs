using System.Windows;
using System.Windows.Media;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Main.Home;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// A Battlegrounds board in one row: up to seven minions, each drawn as <see cref="MinionToken"/> draws it
/// (<see cref="TokenPainter"/>), by one element. <see cref="EmptySlots"/> frames stand in for a board that is still to
/// come. Same as the Avalonia BoardStrip.
/// </summary>
public sealed class BoardStrip : HoverStrip
{
    public static readonly DependencyProperty MinionsProperty = DependencyProperty.Register(
        nameof(Minions), typeof(IReadOnlyList<StripMinion>), typeof(BoardStrip),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, OnItemsChanged));

    public static readonly DependencyProperty EmptySlotsProperty = DependencyProperty.Register(
        nameof(EmptySlots), typeof(int), typeof(BoardStrip),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    private readonly TokenPainter _painter;

    public BoardStrip() => _painter = new(this, cardId => Shown.Any(m => m.Face.CardId == cardId));

    public IReadOnlyList<StripMinion>? Minions { get => (IReadOnlyList<StripMinion>?)GetValue(MinionsProperty); set => SetValue(MinionsProperty, value); }

    public int EmptySlots { get => (int)GetValue(EmptySlotsProperty); set => SetValue(EmptySlotsProperty, value); }

    private IReadOnlyList<StripMinion> Shown => Minions ?? [];

    internal override StripLayout Layout => new(Shown.Count > 0 ? Shown.Count : EmptySlots, ItemHeight * TokenGeometry.Width / TokenGeometry.Height, Gap);

    protected override bool Battlegrounds => true;

    protected override string CardIdOf(int index) => index < Shown.Count ? Shown[index].Face.CardId : string.Empty;

    protected override string Caption(int index) => Shown[index].Tip;

    protected override int ItemCount => Shown.Count;

    protected override string Spoken(int index) => Shown[index].Spoken;

    protected override void Draw(DrawingContext dc, int index, double x, double y, double scale)
    {
        var height = ItemHeight * scale;
        if (index < Shown.Count)
        {
            _painter.Draw(dc, Shown[index].Face, x, y, height / TokenGeometry.Height, TokenGeometry.StripZoomOf(height));
        }
        else
        {
            dc.DrawImage(TokenEffects.Frame, new Rect(x, y, height * TokenGeometry.Width / TokenGeometry.Height, height));
        }
    }
}
