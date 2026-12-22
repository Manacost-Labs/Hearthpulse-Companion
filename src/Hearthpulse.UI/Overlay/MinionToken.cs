using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// A minion as the game draws it on the board: every part of <see cref="TokenGeometry.PartsOf"/>, Taunt's
/// shield and the portrait included, in units of the 88 x 120 cell scaled to the control's height (any size of that
/// aspect). The portrait comes composed from <see cref="TokenPortraits"/>; until CardArt has the art the slot is
/// <c>Surface4</c>, and the token draws again when it arrives. The numbers use the display font, not the game's licensed
/// one, in the <c>KeywordStat*</c> colours of their <see cref="StatTone"/>. Not hit-test visible: the cell that holds it
/// carries the tooltip, the card preview and the accessible name. Same as the WPF MinionToken.
/// </summary>
public sealed class MinionToken : Control
{
    public static readonly StyledProperty<MinionFace?> FaceProperty = AvaloniaProperty.Register<MinionToken, MinionFace?>(nameof(Face));

    private readonly TokenPainter _painter;

    /// <summary>The art CardArt holds in memory for a card; a test may stand in for it.</summary>
    internal static Func<string, Bitmap?> ArtInMemory { get; set; } = static cardId => CardArt.TryGetCached(ArtKind.Portrait, cardId, out var art) ? art : null;

    /// <summary>The card's art once CardArt has loaded it; a test may stand in for it.</summary>
    internal static Func<string, Task<Bitmap?>> ArtArrival { get; set; } = static cardId => CardArt.GetAsync(ArtKind.Portrait, cardId);

    static MinionToken()
    {
        AffectsRender<MinionToken>(FaceProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<MinionToken>(false);
    }

    public MinionToken() => _painter = new(this, cardId => Face?.CardId == cardId);

    public MinionFace? Face { get => GetValue(FaceProperty); set => SetValue(FaceProperty, value); }

    protected override Size MeasureOverride(Size availableSize)
    {
        var height = !double.IsNaN(Height) ? Height
            : !double.IsNaN(Width) ? Width * TokenGeometry.Height / TokenGeometry.Width
            : TokenGeometry.Height;
        return new(height * TokenGeometry.Width / TokenGeometry.Height, height);
    }

    public override void Render(DrawingContext context)
    {
        if (Face is not { Shown: true } face || Bounds.Height <= 0)
        {
            return;
        }

        var scale = Bounds.Height / TokenGeometry.Height;
        _painter.Draw(context, face, (Bounds.Width - (TokenGeometry.Width * scale)) / 2, 0, scale, TokenGeometry.ZoomOf(Bounds.Height));
    }

    /// <summary>
    /// Builds the numbers of <paramref name="faces"/> ahead of the first draw (a hidden panel calls it): the first drawn
    /// number also loads the font face, a few milliseconds of the first hover otherwise.
    /// </summary>
    public static void Prepare(Control owner, IEnumerable<MinionFace> faces)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentNullException.ThrowIfNull(faces);
        foreach (var face in faces)
        {
            TokenPainter.NumberOf(owner, StatNumber.Short(face.Attack));
            TokenPainter.NumberOf(owner, StatNumber.Short(face.Health));
        }
    }
}
