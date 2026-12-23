using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Media;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// The item whose card is open stands a little above the others; the row is drawn again only while an item is on its way
/// up or down. Nothing with motion off.
/// </summary>
public abstract partial class HoverStrip
{
    private static readonly CubicEaseOut LiftEase = new();
    private int _lifted = -1;
    private int _falling = -1;

    /// <summary>How high the falling item stood when it was left.</summary>
    private double _fallsFrom;
    private TimeSpan? _liftStart;
    private TimeSpan _liftTime;
    private bool _lifting;

    /// <summary>Frames are being asked for: an item is on its way.</summary>
    internal bool Lifting => _lifting;

    /// <summary>The item that stands above the others, -1 for none.</summary>
    internal int Lifted => _lifted;

    private void Lift(int index)
    {
        var to = index >= 0 && Motion.On && CardIdOf(index).Length > 0 ? index : -1;
        if (to == _lifted || TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }

        _fallsFrom = _lifted >= 0 ? HeightOf(_lifted) : 0;
        (_falling, _lifted) = (_lifted, to);
        (_liftStart, _liftTime) = (null, TimeSpan.Zero);
        if (!_lifting)
        {
            _lifting = true;
            top.RequestAnimationFrame(OnLiftFrame);
        }
    }

    private void OnLiftFrame(TimeSpan now)
    {
        _liftStart ??= now;
        _liftTime = now - _liftStart.Value;
        InvalidateVisual();
        _lifting = _liftTime < Motion.Settle && TopLevel.GetTopLevel(this) is not null;
        if (_lifting)
        {
            TopLevel.GetTopLevel(this)!.RequestAnimationFrame(OnLiftFrame);
        }
    }

    /// <summary>Other items: nothing of the old ones moves on.</summary>
    private void Settle() => _lifted = _falling = -1;

    internal double HeightOf(int index) =>
        index == _lifted ? StripLayout.Lift * LiftEase.Ease(Math.Min(1, _liftTime / Motion.Fast))
        : index == _falling ? _fallsFrom * (1 - LiftEase.Ease(Math.Min(1, _liftTime / Motion.Settle)))
        : 0;

    private void DrawLifted(DrawingContext context, int index, double x, double y, double scale) => Draw(context, index, x, y - HeightOf(index), scale);
}
