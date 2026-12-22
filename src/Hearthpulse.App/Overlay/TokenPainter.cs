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
    private const double GlyphSize = 100;

    private static readonly Dictionary<(FontFamily Family, char Character), (Geometry Outline, Rect Bounds, double Advance)> Glyphs = [];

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
        if (!TokenPortraits.TryGet(face.CardId, face.Golden, out var portrait)
            && _art.Of(face.CardId, art => TokenPortraits.PrepareAsync(face.CardId, face.Golden, art)) is { } art)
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

    /// <summary>A number from the outlines of its characters, centred on the glyphs, not the line box, as the game centres its digits.</summary>
    internal static TokenNumber NumberOf(FrameworkElement owner, string text)
    {
        var family = owner.TryFindResource("DisplayFont") as FontFamily ?? TextFont.Family;
        var pixelsPerDip = VisualTreeHelper.GetDpi(owner).PixelsPerDip;
        var glyphs = new List<(Geometry Outline, double Left)>(text.Length);
        var bounds = Rect.Empty;
        var left = 0.0;
        foreach (var character in text)
        {
            var glyph = GlyphOf(family, character, pixelsPerDip);
            glyphs.Add((glyph.Outline, left));
            bounds.Union(Rect.Offset(glyph.Bounds, left, 0));
            left += glyph.Advance;
        }

        var size = TokenGeometry.NumberSize(text) / GlyphSize;
        return bounds.IsEmpty ? new([], default, size)
            : new(glyphs, new(bounds.X + (bounds.Width / 2), bounds.Y + (bounds.Height / 2)), Math.Min(size, TokenGeometry.NumberMaxWidth / bounds.Width));
    }

    private void DrawNumber(DrawingContext dc, string text, StatTone tone, Pen outline, double zoom, (double X, double Y) centre)
    {
        var number = NumberOf(owner, text);
        var scale = zoom * number.Scale;
        var pen = new Pen(outline.Brush, outline.Thickness / number.Scale) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        // Stroke first, then fill on top, so the outline sits outside the glyph instead of eating into it.
        Fill(null, pen);
        Fill(Brush(TokenGeometry.BrushKey(tone)), null);

        void Fill(Brush? brush, Pen? stroke)
        {
            foreach (var (glyph, left) in number.Glyphs)
            {
                dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, centre.X + ((left - number.Centre.X) * scale), centre.Y - (number.Centre.Y * scale)));
                dc.DrawGeometry(brush, stroke, glyph);
                dc.Pop();
            }
        }
    }

    /// <summary>
    /// A character's outline at <see cref="GlyphSize"/>, made once. A path laid out for each number takes WPF 1 ms to make and
    /// 1 ms to measure, and Home's boards bring ninety of them at once.
    /// </summary>
    private static (Geometry Outline, Rect Bounds, double Advance) GlyphOf(FontFamily family, char character, double pixelsPerDip)
    {
        if (!Glyphs.TryGetValue((family, character), out var glyph))
        {
            var text = new FormattedText(character.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), GlyphSize, Brushes.Black, pixelsPerDip);
            // The parsed form is one stream WPF sends as it is; a path or a group is written out again at every draw.
            var outline = Frozen(Geometry.Parse(PathGeometry.CreateFromGeometry(text.BuildGeometry(default)).ToString(CultureInfo.InvariantCulture)));
            glyph = Glyphs[(family, character)] = (outline, outline.Bounds, text.WidthIncludingTrailingWhitespace);
        }

        return glyph;
    }

    private static T Frozen<T>(T freezable)
        where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}

/// <summary>A number ready to draw: its characters' outlines with their left edges, the point to centre and the scale.</summary>
internal readonly record struct TokenNumber(IReadOnlyList<(Geometry Outline, double Left)> Glyphs, Point Centre, double Scale);
