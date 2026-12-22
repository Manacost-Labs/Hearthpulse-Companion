using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// One number on a dark capsule beside what it speaks of (<see cref="MedalLayout"/>): filled green when it is
/// <see cref="Good"/>, red digits on the dark plate when it is <see cref="Bad"/>. A changed number fades in over
/// <see cref="Motion.Fast"/> when motion is on; at rest nothing runs. Same as the Avalonia ValueToken.
/// </summary>
public sealed class ValueToken : FrameworkElement
{
    /// <summary>How faint a changed number starts.</summary>
    public const double ChangeFrom = 0.35;

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(ValueToken),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender, (d, e) => ((ValueToken)d).Changed(e.OldValue as string)));

    public static readonly DependencyProperty GoodProperty = DependencyProperty.Register(nameof(Good), typeof(bool), typeof(ValueToken),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty BadProperty = DependencyProperty.Register(nameof(Bad), typeof(bool), typeof(ValueToken),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public string? Text { get => (string?)GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public bool Good { get => (bool)GetValue(GoodProperty); set => SetValue(GoodProperty, value); }

    public bool Bad { get => (bool)GetValue(BadProperty); set => SetValue(BadProperty, value); }

    private double TokenWidth => Math.Max(MedalLayout.TokenMinWidth,
        MedalPainter.Text(this, Text ?? string.Empty, MedalLayout.TokenText, Brushes.Transparent).WidthIncludingTrailingWhitespace + (2 * MedalLayout.TokenPadding));

    protected override AutomationPeer OnCreateAutomationPeer() => new MedalPainter.NamedPeer(this, () => Text ?? string.Empty);

    protected override Size MeasureOverride(Size availableSize) =>
        string.IsNullOrEmpty(Text) ? default : new(TokenWidth + (2 * MedalLayout.Edge), MedalLayout.TokenHeight + (2 * MedalLayout.Edge));

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (Text is not { Length: > 0 } text)
        {
            return;
        }

        var box = new Rect((ActualWidth - TokenWidth) / 2, (ActualHeight - MedalLayout.TokenHeight) / 2, TokenWidth, MedalLayout.TokenHeight);
        var plate = MedalPainter.Brush(this, MedalLayout.PlateKey);
        MedalPainter.DrawPill(drawingContext, box, Good ? MedalPainter.Brush(this, "Positive") : plate, plate);
        var ink = MedalPainter.Brush(this, Good ? MedalLayout.FillTextKey : Bad ? "Negative" : MedalLayout.PlateTextKey);
        MedalPainter.DrawText(this, drawingContext, text, MedalLayout.TokenText, ink, new Point(ActualWidth / 2, ActualHeight / 2));
    }

    private void Changed(string? before)
    {
        if (!string.IsNullOrEmpty(before) && !string.IsNullOrEmpty(Text) && IsVisible && Motion.On)
        {
            BeginAnimation(OpacityProperty, new DoubleAnimation(ChangeFrom, 1, Motion.Fast) { EasingFunction = Motion.Ease, FillBehavior = FillBehavior.Stop });
        }
    }
}
