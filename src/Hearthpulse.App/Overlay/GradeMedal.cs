using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// The grade over one thing to choose: a letter over its number (<see cref="MedalLayout"/>). <see cref="Take"/> fills it
/// with the tier's colour; otherwise it is dark with an arc. Without a <see cref="Letter"/> it is a dash and no number.
/// <see cref="Mark"/> is the player's own choice, a ring and a round sign apart from the grade. One element that draws
/// itself, always one cell large; only what is drawn takes the mouse. Same as the Avalonia GradeMedal.
/// </summary>
public sealed class GradeMedal : FrameworkElement
{
    public static readonly DependencyProperty LetterProperty = Register<string?>(nameof(Letter), null);

    public static readonly DependencyProperty ValueProperty = Register<string?>(nameof(Value), null);

    public static readonly DependencyProperty TakeProperty = Register(nameof(Take), false);

    public static readonly DependencyProperty MarkProperty = Register(nameof(Mark), PlayerMark.None);

    public static readonly DependencyProperty LitProperty = Register(nameof(Lit), false);

    /// <summary>S to E; empty without enough data.</summary>
    public string? Letter { get => (string?)GetValue(LetterProperty); set => SetValue(LetterProperty, value); }

    /// <summary>The number the letter comes from ("3.62", "+4.2"); empty for a card graded by its first copy.</summary>
    public string? Value { get => (string?)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <summary>The advice is to take this one.</summary>
    public bool Take { get => (bool)GetValue(TakeProperty); set => SetValue(TakeProperty, value); }

    /// <summary>What the player decided themselves.</summary>
    public PlayerMark Mark { get => (PlayerMark)GetValue(MarkProperty); set => SetValue(MarkProperty, value); }

    /// <summary>The mouse is on a medal that can be clicked.</summary>
    public bool Lit { get => (bool)GetValue(LitProperty); set => SetValue(LitProperty, value); }

    private static DependencyProperty Register<T>(string name, T fallback) =>
        DependencyProperty.Register(name, typeof(T), typeof(GradeMedal), new FrameworkPropertyMetadata(fallback, FrameworkPropertyMetadataOptions.AffectsRender));

    protected override AutomationPeer OnCreateAutomationPeer() => new MedalPainter.NamedPeer(this, () => MedalLayout.Name(Letter, Value, Take));

    protected override Size MeasureOverride(Size availableSize) => new(MedalLayout.Width, MedalLayout.Height);

    protected override void OnRender(DrawingContext drawingContext)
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
            drawingContext.DrawEllipse(MedalPainter.Brush(this, ring), null, centre, radius, radius);
        }

        drawingContext.DrawEllipse(plate, null, centre, size.Radius, size.Radius);
        if (Take)
        {
            var radius = size.Radius - MedalLayout.Edge;
            drawingContext.DrawEllipse(tier, null, centre, radius, radius);
        }
        else
        {
            DrawArc(drawingContext, centre, size.Radius - MedalLayout.Edge - (MedalLayout.ArcStroke / 2), tier);
        }

        var ink = MedalPainter.Brush(this, MedalLayout.FillTextKey);
        MedalPainter.DrawText(this, drawingContext, graded ? Letter! : "–", size.Letter, Take ? ink : tier, centre);
        if (graded && Value is { Length: > 0 } value)
        {
            MedalPainter.DrawCapsule(this, drawingContext, value, size.Number, Take ? tier : plate, Take ? ink : MedalPainter.Brush(this, MedalLayout.PlateTextKey), Take);
        }

        if (Mark != PlayerMark.None)
        {
            DrawMark(drawingContext, new Point(centre.X + (size.Radius * 0.75), centre.Y - (size.Radius * 0.7)));
        }
    }

    private void DrawArc(DrawingContext dc, Point centre, double radius, Brush tier)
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
            path.BeginFigure(new Point(centre.X, centre.Y - radius), isFilled: false, isClosed: false);
            path.ArcTo(new Point(centre.X + (radius * Math.Sin(angle)), centre.Y - (radius * Math.Cos(angle))), new Size(radius, radius), 0, share > 0.5,
                SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }

        arc.Freeze();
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

/// <summary>What <see cref="GradeMedal"/> and <see cref="ValueToken"/> draw alike. Same as the Avalonia MedalPainter.</summary>
internal static class MedalPainter
{
    public static Brush Brush(FrameworkElement owner, string key) => owner.TryFindResource(key) as Brush ?? Brushes.Transparent;

    /// <summary>A line with round ends.</summary>
    public static Pen Line(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        return pen;
    }

    /// <summary>The text of a medal or a token, set in the display font.</summary>
    public static FormattedText Text(FrameworkElement owner, string text, double size, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(owner.TryFindResource("DisplayFont") as FontFamily ?? TextFont.Family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, brush,
            VisualTreeHelper.GetDpi(owner).PixelsPerDip);

    /// <summary>Draws <paramref name="text"/> with the middle of its capitals and digits on <paramref name="centre"/>.</summary>
    public static void DrawText(FrameworkElement owner, DrawingContext dc, string text, double size, Brush brush, Point centre)
    {
        var laid = Text(owner, text, size, brush);
        dc.DrawText(laid, new Point(centre.X - (laid.WidthIncludingTrailingWhitespace / 2), centre.Y + (size * MedalLayout.HalfCapital) - laid.Baseline));
    }

    /// <summary>Letters with a dark line round them, for text with nothing of ours behind it.</summary>
    public static void DrawOutlined(FrameworkElement owner, DrawingContext dc, FormattedText text, Brush ink, Point at)
    {
        var letters = text.BuildGeometry(at);
        letters.Freeze();
        var pen = new Pen(Brush(owner, "TileNameShadow"), CardRowLayout.Outline) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, letters);
        dc.DrawGeometry(ink, null, letters);
    }

    /// <summary>The number's capsule at the foot of a medal, with a dark edge of its own when it is <paramref name="edged"/>.</summary>
    public static void DrawCapsule(FrameworkElement owner, DrawingContext dc, string value, double size, Brush fill, Brush ink, bool edged)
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
    public static void DrawPill(DrawingContext dc, Rect box, Brush fill, Brush? edge)
    {
        if (edge is not null)
        {
            var outer = Rect.Inflate(box, MedalLayout.Edge, MedalLayout.Edge);
            dc.DrawRoundedRectangle(edge, null, outer, outer.Height / 2, outer.Height / 2);
        }

        dc.DrawRoundedRectangle(fill, null, box, box.Height / 2, box.Height / 2);
    }

    /// <summary>One picture for UI Automation, named when it is asked, so the name follows the language and the numbers.</summary>
    internal sealed class NamedPeer(FrameworkElement owner, Func<string> name) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;

        protected override string GetClassNameCore() => Owner.GetType().Name;

        protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } given ? given : name();
    }
}
