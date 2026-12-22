using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// Draws minions for one element, <see cref="MinionToken"/> or a <see cref="BoardStrip"/>: the parts, the composed
/// portrait and the numbers, in units of the 88 x 120 cell. Art that is not in memory comes through
/// <see cref="TokenArt"/>, which draws the element again. UI thread only.
/// Same as the Avalonia TokenPainter.
/// </summary>
internal sealed class TokenPainter(FrameworkElement owner, Func<string, bool> draws)
{
    /// <summary>The numbers drawn so far, built once: a hover redraws seven tokens on the UI thread.</summary>
    private static readonly Dictionary<(FontFamily Family, string Text), Geometry> Numbers = [];

    private readonly TokenArt _art = new(owner, draws);

    /// <summary>Draws <paramref name="face"/> at <paramref name="scale"/> with the cell's left top corner at <paramref name="x"/>, <paramref name="y"/>.</summary>
    public void Draw(DrawingContext drawingContext, MinionFace face, double x, double y, double scale, TokenZoom zoom)
    {
        drawingContext.PushTransform(new MatrixTransform(scale, 0, 0, scale, x, y));
        var outline = new Pen(Brush(TokenGeometry.OutlineKey), TokenGeometry.NumberOutlineAt(scale) / zoom.Number) { LineJoin = PenLineJoin.Round };
        outline.Freeze();
        foreach (var part in TokenGeometry.PartsOf(face))
        {
            switch (part)
            {
                case TokenPart.TauntShield:
                    Draw(drawingContext, TokenEffects.Taunt, TokenGeometry.Cell);
                    break;
                case TokenPart.Portrait:
                    DrawPortrait(drawingContext, face);
                    break;
                case TokenPart.StealthMist:
                    Draw(drawingContext, TokenEffects.Stealth, TokenGeometry.Cell);
                    break;
                case TokenPart.Frame:
                    Draw(drawingContext, TokenEffects.Frame, TokenGeometry.Cell);
                    break;
                case TokenPart.GoldenFrame:
                    Draw(drawingContext, TokenEffects.GoldenFrame, TokenGeometry.Cell);
                    break;
                case TokenPart.RebornRing:
                    Draw(drawingContext, TokenEffects.Reborn, TokenGeometry.Cell);
                    break;
                case TokenPart.ShieldBubble:
                    Draw(drawingContext, TokenEffects.DivineShield, TokenGeometry.Cell);
                    break;
                case TokenPart.WindGusts:
                    Draw(drawingContext, TokenEffects.Wind, TokenGeometry.Cell);
                    break;
                case TokenPart.MegaGusts:
                    Draw(drawingContext, TokenEffects.MegaWind, TokenGeometry.Cell);
                    break;
                case TokenPart.LegendaryDragon:
                    Draw(drawingContext, face.Golden ? TokenEffects.GoldenDragon : TokenEffects.Dragon, TokenGeometry.Cell);
                    break;
                case TokenPart.Frozen:
                    Draw(drawingContext, TokenEffects.Frozen, TokenGeometry.Cell);
                    break;
                case TokenPart.Immune:
                    Draw(drawingContext, TokenEffects.Immune, TokenGeometry.Cell);
                    break;
                case TokenPart.Silenced:
                    Draw(drawingContext, TokenEffects.Silenced, TokenGeometry.Cell);
                    break;
                case TokenPart.Elusive:
                    Draw(drawingContext, TokenEffects.Elusive, TokenGeometry.Cell);
                    break;
                case TokenPart.Trigger:
                    Draw(drawingContext, TokenEffects.Trigger, TokenGeometry.Trigger);
                    break;
                case TokenPart.DeathrattleMark:
                    Draw(drawingContext, TokenEffects.Deathrattle, TokenGeometry.Deathrattle);
                    break;
                case TokenPart.TierShield:
                    Draw(drawingContext, TokenEffects.Tier(face.Tier), TokenGeometry.Tier);
                    break;
                case TokenPart.AttackGem:
                    Draw(drawingContext, TokenEffects.Attack, TokenGeometry.Grow(TokenGeometry.Attack, TokenGeometry.AttackNumber, zoom.Gem));
                    DrawNumber(drawingContext, StatNumber.Short(face.Attack), face.AttackTone, outline, zoom.Number, TokenGeometry.AttackNumber);
                    break;
                case TokenPart.HealthDrop:
                    Draw(drawingContext, TokenEffects.Health, TokenGeometry.Grow(TokenGeometry.Health, TokenGeometry.HealthNumber, zoom.Gem));
                    DrawNumber(drawingContext, StatNumber.Short(face.Health), face.HealthTone, outline, zoom.Number, TokenGeometry.HealthNumber);
                    break;
                case TokenPart.PoisonVial or TokenPart.VenomVial:
                    Draw(drawingContext, TokenEffects.Poison, TokenGeometry.Vial);
                    break;
            }
        }

        drawingContext.Pop();
    }

    private static void Draw(DrawingContext dc, ImageSource picture, TokenBox box) =>
        dc.DrawImage(picture, new Rect(box.X, box.Y, box.Width, box.Height));

    private Brush Brush(string key) => owner.TryFindResource(key) as Brush ?? Brushes.Transparent;

    /// <summary>The composed portrait; while CardArt has no art for the card, the slot in <c>Surface4</c>, and the art asked for.</summary>
    private void DrawPortrait(DrawingContext dc, MinionFace face)
    {
        if (!TokenPortraits.TryGet(face.CardId, face.Golden, out var portrait) && _art.Of(face.CardId) is { } art)
        {
            portrait = TokenPortraits.For(face.CardId, face.Golden, art);
        }

        if (portrait is not null)
        {
            dc.DrawDrawing(portrait);
            return;
        }

        var box = TokenGeometry.PortraitBox(face.Golden);
        dc.PushOpacityMask(TokenPortraits.MaskOf(face.Golden));
        dc.DrawRectangle(Brush("Surface4"), null, new Rect(box.X, box.Y, box.Width, box.Height));
        dc.Pop();
    }

    internal static Geometry NumberOf(FrameworkElement owner, string text)
    {
        var family = owner.TryFindResource("DisplayFont") as FontFamily ?? TextFont.Family;
        if (!Numbers.TryGetValue((family, text), out var glyphs))
        {
            // Scrolling History can visit the whole 0..999 range before coming back to the first game.
            if (Numbers.Count >= 1024)
            {
                Numbers.Clear();
            }

            glyphs = Numbers[(family, text)] = Number(family, text, VisualTreeHelper.GetDpi(owner).PixelsPerDip);
        }

        return glyphs;
    }

    private void DrawNumber(DrawingContext dc, string text, StatTone tone, Pen outline, double zoom, (double X, double Y) centre)
    {
        var glyphs = NumberOf(owner, text);
        dc.PushTransform(new MatrixTransform(zoom, 0, 0, zoom, centre.X, centre.Y));
        // Stroke first, then fill on top, so the outline sits outside the glyph instead of eating into it.
        dc.DrawGeometry(null, outline, glyphs);
        dc.DrawGeometry(Brush(TokenGeometry.BrushKey(tone)), null, glyphs);
        dc.Pop();
    }

    /// <summary>A number's outline centred on the origin: centred on the glyphs, not the line box, as the game centres its digits.</summary>
    private static Geometry Number(FontFamily family, string text, double pixelsPerDip)
    {
        var number = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), TokenGeometry.NumberSize(text), Brushes.Black, pixelsPerDip);
        // BuildGeometry can return nested groups. WPF expands those into transformed figures every time
        // a recycled row sends them to the compositor. Keep the equivalent single path in the number cache.
        var glyphs = PathGeometry.CreateFromGeometry(number.BuildGeometry(default));
        var bounds = glyphs.Bounds;
        if (!bounds.IsEmpty)
        {
            var scale = Math.Min(1, TokenGeometry.NumberMaxWidth / bounds.Width);
            var place = new TransformGroup();
            place.Children.Add(new TranslateTransform(-(bounds.Left + (bounds.Width / 2)), -(bounds.Top + (bounds.Height / 2))));
            place.Children.Add(new ScaleTransform(scale, scale));
            glyphs.Transform = place;
        }

        return Frozen(glyphs);
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
