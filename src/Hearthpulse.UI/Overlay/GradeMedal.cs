using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// The grade over one thing to choose: a letter over its number (<see cref="MedalLayout"/>). <see cref="Take"/> fills it
/// with the tier's colour; otherwise it is dark with an arc. Without a <see cref="Letter"/> it is a dash and no number.
/// <see cref="Mark"/> is the player's own choice, a ring and a round sign apart from the grade. One element that draws
/// itself, always one cell large; only what is drawn takes the mouse. Same as the WPF GradeMedal.
/// </summary>
public sealed class GradeMedal : Control
{
    public static readonly StyledProperty<string?> LetterProperty = AvaloniaProperty.Register<GradeMedal, string?>(nameof(Letter));

    public static readonly StyledProperty<string?> ValueProperty = AvaloniaProperty.Register<GradeMedal, string?>(nameof(Value));

    public static readonly StyledProperty<bool> TakeProperty = AvaloniaProperty.Register<GradeMedal, bool>(nameof(Take));

    public static readonly StyledProperty<PlayerMark> MarkProperty = AvaloniaProperty.Register<GradeMedal, PlayerMark>(nameof(Mark));

    public static readonly StyledProperty<bool> LitProperty = AvaloniaProperty.Register<GradeMedal, bool>(nameof(Lit));

    static GradeMedal() => AffectsRender<GradeMedal>(LetterProperty, ValueProperty, TakeProperty, MarkProperty, LitProperty);

    /// <summary>S to E; empty without enough data.</summary>
    public string? Letter { get => GetValue(LetterProperty); set => SetValue(LetterProperty, value); }

    /// <summary>The number the letter comes from ("3.62", "+4.2"); empty for a card graded by its first copy.</summary>
    public string? Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>The advice is to take this one.</summary>
    public bool Take { get => GetValue(TakeProperty); set => SetValue(TakeProperty, value); }

    /// <summary>What the player decided themselves.</summary>
    public PlayerMark Mark { get => GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    /// <summary>The mouse is on a medal that can be clicked.</summary>
    public bool Lit { get => GetValue(LitProperty); set => SetValue(LitProperty, value); }

    protected override AutomationPeer OnCreateAutomationPeer() => new MedalPainter.NamedPeer(this, () => MedalLayout.Name(Letter, Value, Take));

    protected override Size MeasureOverride(Size availableSize) => new(MedalLayout.Width, MedalLayout.Height);

    public override void Render(DrawingContext context)
    {
        var graded = !string.IsNullOrEmpty(Letter);
        var size = MedalLayout.Of(Take);
        var centre = new Point(MedalLayout.Width / 2, size.Middle);
        var plate = MedalPainter.Brush(this, MedalLayout.PlateKey);
        var tier = MedalPainter.Brush(this, DisplayRules.BrushKey(Letter));
        var ring = Mark == PlayerMark.Kept ? "Accent" : Lit ? MedalLayout.PlateTextKey : null;
        if (ring is not null)
        {
            var radius = size.Radius + MedalLayout.Ring;
            context.DrawEllipse(MedalPainter.Brush(this, ring), null, centre, radius, radius);
        }

        context.DrawEllipse(plate, null, centre, size.Radius, size.Radius);
        if (Take)
        {
            var radius = size.Radius - MedalLayout.Edge;
            context.DrawEllipse(tier, null, centre, radius, radius);
        }
        else
        {
            DrawArc(context, centre, size.Radius - MedalLayout.Edge - (MedalLayout.ArcStroke / 2), tier);
        }

        var ink = MedalPainter.Brush(this, MedalLayout.FillTextKey);
        MedalPainter.DrawText(this, context, graded ? Letter! : "–", size.Letter, Take ? ink : tier, centre);
        if (graded && Value is { Length: > 0 } value)
        {
            MedalPainter.DrawCapsule(this, context, value, size.Number, Take ? tier : plate, Take ? ink : MedalPainter.Brush(this, MedalLayout.PlateTextKey), Take);
        }

        if (Mark != PlayerMark.None)
        {
            DrawMark(context, new Point(centre.X + (size.Radius * 0.75), centre.Y - (size.Radius * 0.7)));
        }
    }

    private void DrawArc(DrawingContext dc, Point centre, double radius, IBrush tier)
    {
        dc.DrawEllipse(null, MedalPainter.Line(MedalPainter.Brush(this, MedalLayout.TrackKey), MedalLayout.ArcStroke), centre, radius, radius);
        var share = MedalLayout.Arc(Letter);
        if (share <= 0)
        {
            return;
        }

        var pen = MedalPainter.Line(tier, MedalLayout.ArcStroke);
        if (share >= 1)
        {
            dc.DrawEllipse(null, pen, centre, radius, radius);
            return;
        }

        var angle = share * 2 * Math.PI;
        var arc = new StreamGeometry();
        using (var path = arc.Open())
        {
            path.BeginFigure(new Point(centre.X, centre.Y - radius), isFilled: false);
            path.ArcTo(new Point(centre.X + (radius * Math.Sin(angle)), centre.Y - (radius * Math.Cos(angle))), new Size(radius, radius), 0, share > 0.5,
                SweepDirection.Clockwise);
            path.EndFigure(isClosed: false);
        }

        dc.DrawGeometry(null, pen, arc);
    }

    /// <summary>The player's own choice: a tick on the accent for a kept card, a cross on the dark plate for a replaced one.</summary>
    private void DrawMark(DrawingContext dc, Point centre)
    {
        var kept = Mark == PlayerMark.Kept;
        var radius = MedalLayout.MarkRadius;
        dc.DrawEllipse(MedalPainter.Brush(this, MedalLayout.PlateKey), null, centre, radius, radius);
        dc.DrawEllipse(MedalPainter.Brush(this, kept ? "Accent" : MedalLayout.TrackKey), null, centre, radius - 2, radius - 2);
        var pen = MedalPainter.Line(MedalPainter.Brush(this, kept ? "OnAccent" : MedalLayout.PlateTextKey), MedalLayout.MarkStroke);
        if (kept)
        {
            dc.DrawLine(pen, new Point(centre.X - 5, centre.Y), new Point(centre.X - 1.5, centre.Y + 4));
            dc.DrawLine(pen, new Point(centre.X - 1.5, centre.Y + 4), new Point(centre.X + 5, centre.Y - 4));
        }
        else
        {
            dc.DrawLine(pen, new Point(centre.X - 4, centre.Y - 4), new Point(centre.X + 4, centre.Y + 4));
            dc.DrawLine(pen, new Point(centre.X + 4, centre.Y - 4), new Point(centre.X - 4, centre.Y + 4));
        }
    }
}

/// <summary>What <see cref="GradeMedal"/> and <see cref="ValueToken"/> draw alike. Same as the WPF MedalPainter.</summary>
internal static class MedalPainter
{
    public static IBrush Brush(Control owner, string key) =>
        owner.TryFindResource(key, owner.ActualThemeVariant, out var found) && found is IBrush brush ? brush : Brushes.Transparent;

    /// <summary>A line with round ends.</summary>
    public static Pen Line(IBrush brush, double thickness) => new(brush, thickness, lineCap: PenLineCap.Round);

    /// <summary>The text of a medal or a token, set in the display font.</summary>
    public static FormattedText Text(Control owner, string text, double size, IBrush brush)
    {
        var family = owner.TryFindResource("DisplayFont", owner.ActualThemeVariant, out var found) && found is FontFamily font ? font : FontFamily.Default;
        return new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(family, FontStyle.Normal, FontWeight.SemiBold), size, brush);
    }

    /// <summary>Draws <paramref name="text"/> with the middle of its capitals and digits on <paramref name="centre"/>.</summary>
    public static void DrawText(Control owner, DrawingContext dc, string text, double size, IBrush brush, Point centre)
    {
        var laid = Text(owner, text, size, brush);
        dc.DrawText(laid, new Point(centre.X - (laid.WidthIncludingTrailingWhitespace / 2), centre.Y + (size * MedalLayout.HalfCapital) - laid.Baseline));
    }

    /// <summary>Letters with a dark line round them, for text with nothing of ours behind it.</summary>
    public static void DrawOutlined(Control owner, DrawingContext dc, FormattedText text, IBrush ink, Point at)
    {
        if (text.BuildGeometry(at) is not { } letters)
        {
            return;
        }

        dc.DrawGeometry(null, new Pen(Brush(owner, "TileNameShadow"), CardRowLayout.Outline, lineJoin: PenLineJoin.Round), letters);
        dc.DrawGeometry(ink, null, letters);
    }

    /// <summary>The number's capsule at the foot of a medal, with a dark edge of its own when it is <paramref name="edged"/>.</summary>
    public static void DrawCapsule(Control owner, DrawingContext dc, string value, double size, IBrush fill, IBrush ink, bool edged)
    {
        var room = MedalLayout.Width - (2 * (MedalLayout.CapsulePadding + MedalLayout.Edge));
        var whole = Text(owner, value, size, ink).WidthIncludingTrailingWhitespace;
        var fit = Math.Min(1, room / whole);
        var width = Math.Max(MedalLayout.CapsuleHeight, (whole * fit) + (2 * MedalLayout.CapsulePadding));
        var box = new Rect((MedalLayout.Width - width) / 2, MedalLayout.CapsuleBottom - MedalLayout.CapsuleHeight, width, MedalLayout.CapsuleHeight);
        DrawPill(dc, box, fill, edged ? Brush(owner, MedalLayout.PlateKey) : null);
        DrawText(owner, dc, value, size * fit, ink, new Point(MedalLayout.Width / 2, box.Y + (box.Height / 2)));
    }

    /// <summary>A capsule filling <paramref name="box"/>, <paramref name="edge"/> outside it.</summary>
    public static void DrawPill(DrawingContext dc, Rect box, IBrush fill, IBrush? edge)
    {
        if (edge is not null)
        {
            var outer = box.Inflate(MedalLayout.Edge);
            dc.DrawRectangle(edge, null, outer, outer.Height / 2, outer.Height / 2);
        }

        dc.DrawRectangle(fill, null, box, box.Height / 2, box.Height / 2);
    }

    /// <summary>One picture for UI Automation, named when it is asked, so the name follows the language and the numbers.</summary>
    internal sealed class NamedPeer(Control owner, Func<string> name) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => Owner.GetType().Name;

        protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } given ? given : name();
    }
}
