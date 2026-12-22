using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Controls;

/// <summary>
/// The item whose card is open stands a little above the others: the row is drawn once per change, and the way up and
/// down is a transform the compositor moves. Nothing with motion off.
/// </summary>
public abstract partial class HoverStrip
{
    private TranslateTransform? _up;
    private TranslateTransform? _down;
    private int _lifted = -1;
    private int _falling = -1;

    /// <summary>The item that stands above the others, -1 for none.</summary>
    internal int Lifted => _lifted;

    private void Lift(int index)
    {
        var to = index >= 0 && Motion.On && CardIdOf(index).Length > 0 ? index : -1;
        if (to == _lifted)
        {
            return;
        }

        (_falling, _lifted) = (_lifted, to);
        if (_falling >= 0)
        {
            _down = Moving(_up?.Y ?? 0, 0, Motion.Settle);
        }

        if (_lifted >= 0)
        {
            _up = Moving(0, -StripLayout.Lift, Motion.Fast);
        }

        InvalidateVisual();
    }

    /// <summary>Other items: nothing of the old ones moves on.</summary>
    private void Settle() => _lifted = _falling = -1;

    private void DrawLifted(DrawingContext dc, int index, double x, double y, double scale)
    {
        var shift = index == _lifted ? _up : index == _falling ? _down : null;
        if (shift is null)
        {
            Draw(dc, index, x, y, scale);
            return;
        }

        dc.PushTransform(shift);
        Draw(dc, index, x, y, scale);
        dc.Pop();
    }

    private static TranslateTransform Moving(double from, double to, TimeSpan duration)
    {
        var shift = new TranslateTransform(0, to);
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from, to, duration, FillBehavior.Stop) { EasingFunction = Motion.Ease });
        return shift;
    }
}
