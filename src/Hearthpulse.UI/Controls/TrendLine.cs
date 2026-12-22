using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// A line of values without axes, from the first to the last, which gets a dot: where the rating is going, beside its
/// number. The line is <c>Muted</c>, the dot <c>Text</c>. Same as the WPF TrendLine.
/// </summary>
public sealed class TrendLine : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> PointsProperty = AvaloniaProperty.Register<TrendLine, IReadOnlyList<double>?>(nameof(Points));

    static TrendLine() => AffectsRender<TrendLine>(PointsProperty);

    public IReadOnlyList<double>? Points { get => GetValue(PointsProperty); set => SetValue(PointsProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(Math.Min(availableSize.Width, TrendGeometry.Widest), 0);

    public override void Render(DrawingContext context)
    {
        var points = TrendGeometry.Of(Points ?? [], Bounds.Width, Bounds.Height);
        if (points.Count < 2)
        {
            return;
        }

        var line = new PolylineGeometry(points.Select(p => new Point(p.X, p.Y)), isFilled: false);
        context.DrawGeometry(null, new Pen(Brush("Muted"), TrendGeometry.Stroke, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), line);
        context.DrawEllipse(Brush("Text"), null, new Point(points[^1].X, points[^1].Y), TrendGeometry.Dot, TrendGeometry.Dot);
    }

    private IBrush? Brush(string key) => this.TryFindResource(key, ActualThemeVariant, out var value) ? value as IBrush : null;
}
