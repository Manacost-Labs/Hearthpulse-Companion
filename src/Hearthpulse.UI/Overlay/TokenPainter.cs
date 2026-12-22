using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Media.Immutable;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Cards;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// Draws minions for one element, <see cref="MinionToken"/> or a <see cref="BoardStrip"/>: the parts, the composed
/// portrait and the numbers, in units of the 88 x 120 cell. Art that is not in memory comes through
/// <see cref="TokenArt"/>, which draws the element again. UI thread only.
/// Same as the WPF TokenPainter.
/// </summary>
internal sealed class TokenPainter(Control owner, Func<string, bool> draws)
{
    private static readonly RenderOptions Sharp = new() { BitmapInterpolationMode = BitmapInterpolationMode.HighQuality };

    /// <summary>The numbers drawn so far, built once: a hover redraws seven tokens on the UI thread.</summary>
    private static readonly Dictionary<(FontFamily Family, string Text), Geometry?> Numbers = [];

    private readonly TokenArt _art = new(owner, draws);

    /// <summary>Draws <paramref name="face"/> at <paramref name="scale"/> with the cell's left top corner at <paramref name="x"/>, <paramref name="y"/>.</summary>
    public void Draw(DrawingContext context, MinionFace face, double x, double y, double scale, TokenZoom zoom)
    {
        using var place = context.PushTransform(Matrix.CreateScale(scale, scale) * Matrix.CreateTranslation(x, y));
        var outline = new ImmutablePen(Find<IBrush>(TokenGeometry.OutlineKey)?.ToImmutable() ?? Brushes.Transparent, TokenGeometry.NumberOutlineAt(scale) / zoom.Number, lineJoin: PenLineJoin.Round);
        foreach (var part in TokenGeometry.PartsOf(face))
        {
            switch (part)
            {
                case TokenPart.TauntShield:
                    Draw(context, TokenEffects.Taunt, TokenGeometry.Cell);
                    break;
                case TokenPart.Portrait:
                    DrawPortrait(context, face);
                    break;
                case TokenPart.StealthMist:
                    Draw(context, TokenEffects.Stealth, TokenGeometry.Cell);
                    break;
                case TokenPart.Frame:
                    Draw(context, TokenEffects.Frame, TokenGeometry.Cell);
                    break;
                case TokenPart.GoldenFrame:
                    Draw(context, TokenEffects.GoldenFrame, TokenGeometry.Cell);
                    break;
                case TokenPart.RebornRing:
                    Draw(context, TokenEffects.Reborn, TokenGeometry.Cell);
                    break;
                case TokenPart.ShieldBubble:
                    Draw(context, TokenEffects.DivineShield, TokenGeometry.Cell);
                    break;
                case TokenPart.WindGusts:
                    Draw(context, TokenEffects.Wind, TokenGeometry.Cell);
                    break;
                case TokenPart.MegaGusts:
                    Draw(context, TokenEffects.MegaWind, TokenGeometry.Cell);
                    break;
                case TokenPart.LegendaryDragon:
                    Draw(context, face.Golden ? TokenEffects.GoldenDragon : TokenEffects.Dragon, TokenGeometry.Cell);
                    break;
                case TokenPart.Frozen:
                    Draw(context, TokenEffects.Frozen, TokenGeometry.Cell);
                    break;
                case TokenPart.Immune:
                    Draw(context, TokenEffects.Immune, TokenGeometry.Cell);
                    break;
                case TokenPart.Silenced:
                    Draw(context, TokenEffects.Silenced, TokenGeometry.Cell);
                    break;
                case TokenPart.Elusive:
                    Draw(context, TokenEffects.Elusive, TokenGeometry.Cell);
                    break;
                case TokenPart.Trigger:
                    Draw(context, TokenEffects.Trigger, TokenGeometry.Trigger);
                    break;
                case TokenPart.DeathrattleMark:
                    Draw(context, TokenEffects.Deathrattle, TokenGeometry.Deathrattle);
                    break;
                case TokenPart.TierShield:
                    Draw(context, TokenEffects.Tier(face.Tier), TokenGeometry.Tier);
                    break;
                case TokenPart.AttackGem:
                    Draw(context, TokenEffects.Attack, TokenGeometry.Grow(TokenGeometry.Attack, TokenGeometry.AttackNumber, zoom.Gem));
                    DrawNumber(context, StatNumber.Short(face.Attack), face.AttackTone, outline, zoom.Number, TokenGeometry.AttackNumber);
                    break;
                case TokenPart.HealthDrop:
                    Draw(context, TokenEffects.Health, TokenGeometry.Grow(TokenGeometry.Health, TokenGeometry.HealthNumber, zoom.Gem));
                    DrawNumber(context, StatNumber.Short(face.Health), face.HealthTone, outline, zoom.Number, TokenGeometry.HealthNumber);
                    break;
                case TokenPart.PoisonVial or TokenPart.VenomVial:
                    Draw(context, TokenEffects.Poison, TokenGeometry.Vial);
                    break;
            }
        }
    }

    /// <summary>The game's pictures with the high-quality filter; the portrait keeps the default one (see DrawPortrait).</summary>
    private static void Draw(DrawingContext context, IImage picture, TokenBox box)
    {
        using (context.PushRenderOptions(Sharp))
        {
            context.DrawImage(picture, new Rect(box.X, box.Y, box.Width, box.Height));
        }
    }

    private T? Find<T>(string key)
        where T : class =>
        owner.TryFindResource(key, owner.ActualThemeVariant, out var value) ? value as T : null;

    /// <summary>
    /// The composed portrait, with the default filter (the high-quality one softened the art at the overlay's scale 0.7);
    /// while CardArt has no art for the card, the slot in <c>Surface4</c>, and the art asked for.
    /// </summary>
    private void DrawPortrait(DrawingContext context, MinionFace face)
    {
        var box = TokenGeometry.PortraitBox(face.Golden);
        var rect = new Rect(box.X, box.Y, box.Width, box.Height);
        if (!TokenPortraits.TryGet(face.CardId, face.Golden, out var portrait)
            && _art.Of(face.CardId, art => TokenPortraits.PrepareAsync(face.CardId, face.Golden, art)) is { } art)
        {
            portrait = TokenPortraits.For(face.CardId, face.Golden, art);
        }

        if (portrait is not null)
        {
            context.DrawImage(portrait, rect);
            return;
        }

        // Keep the mask relative to (0, 0), as in TokenPortraits.Compose. On a scaled export the
        // immediate renderer offsets a non-zero mask and loses the token transform on the next number.
        var slot = new Rect(rect.Size);
        using (context.PushTransform(Matrix.CreateTranslation(rect.X, rect.Y)))
        using (context.PushOpacityMask(TokenPortraits.MaskOf(face.Golden), slot))
        {
            context.FillRectangle(Find<IBrush>("Surface4") ?? Brushes.Transparent, slot);
        }
    }

    internal static Geometry? NumberOf(Control owner, string text)
    {
        var family = owner.TryFindResource("DisplayFont", owner.ActualThemeVariant, out var value) && value is FontFamily font ? font : FontFamily.Default;
        if (!Numbers.TryGetValue((family, text), out var glyphs))
        {
            // Scrolling History can visit the whole 0..999 range before coming back to the first game.
            if (Numbers.Count >= 1024)
            {
                Numbers.Clear();
            }

            glyphs = Numbers[(family, text)] = Number(family, text);
        }

        return glyphs;
    }

    private void DrawNumber(DrawingContext context, string text, StatTone tone, IPen outline, double zoom, (double X, double Y) centre)
    {
        if (NumberOf(owner, text) is not { } glyphs)
        {
            return;
        }

        using (context.PushTransform(new Matrix(zoom, 0, 0, zoom, centre.X, centre.Y)))
        {
            // Stroke first, then fill on top, so the outline sits outside the glyph instead of eating into it.
            context.DrawGeometry(null, outline, glyphs);
            context.DrawGeometry(Find<IBrush>(TokenGeometry.BrushKey(tone)) ?? Brushes.Transparent, null, glyphs);
        }
    }

    /// <summary>A number's outline centred on the origin: centred on the glyphs, not the line box, as the game centres its digits.</summary>
    private static Geometry? Number(FontFamily family, string text)
    {
        var number = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(family, FontStyle.Normal, FontWeight.SemiBold), TokenGeometry.NumberSize(text), Brushes.Black);
        if (number.BuildGeometry(default) is not { Bounds.Width: > 0 } glyphs)
        {
            return null;
        }

        var bounds = glyphs.Bounds;
        var scale = Math.Min(1, TokenGeometry.NumberMaxWidth / bounds.Width);
        glyphs.Transform = new MatrixTransform(Matrix.CreateTranslation(-bounds.Center.X, -bounds.Center.Y) * Matrix.CreateScale(scale, scale));
        return glyphs;
    }
}
