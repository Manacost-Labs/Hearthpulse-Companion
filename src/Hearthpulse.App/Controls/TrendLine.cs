using System.Windows;
using System.Windows.Media;

namespace Hearthpulse.App.Controls;

/// <summary>
/// A line of values without axes, from the first to the last, which gets a dot: where the rating is going, beside its
/// number. The line is <c>Muted</c>, the dot <c>Text</c>. Same as the Avalonia TrendLine.
/// </summary>
public sealed class TrendLine : FrameworkElement
{
    public static readonly DependencyProperty PointsProperty = DependencyProperty.Register(
        nameof(Points), typeof(IReadOnlyList<double>), typeof(TrendLine), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Points { get => (IReadOnlyList<double>?)GetValue(PointsProperty); set => SetValue(PointsProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(Math.Min(availableSize.Width, TrendGeometry.Widest), 0);

    protected override void OnRender(DrawingContext drawingContext)
    {
        var points = TrendGeometry.Of(Points ?? [], ActualWidth, ActualHeight);
        if (points.Count < 2)
        {
            return;
        }

        var line = new StreamGeometry();
        using (var path = line.Open())
        {
            path.BeginFigure(new Point(points[0].X, points[0].Y), isFilled: false, isClosed: false);
            path.PolyLineTo(points.Skip(1).Select(p => new Point(p.X, p.Y)).ToList(), isStroked: true, isSmoothJoin: true);
        }

        line.Freeze();
        var pen = new Pen(Brush("Muted"), TrendGeometry.Stroke) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round };
        pen.Freeze();
        drawingContext.DrawGeometry(null, pen, line);
        drawingContext.DrawEllipse(Brush("Text"), null, new Point(points[^1].X, points[^1].Y), TrendGeometry.Dot, TrendGeometry.Dot);
    }

    private Brush Brush(string key) => TryFindResource(key) as Brush ?? Brushes.Transparent;
}
