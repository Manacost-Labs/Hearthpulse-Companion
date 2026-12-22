using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Hearthpulse.Core;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// One number on a dark capsule beside what it speaks of (<see cref="MedalLayout"/>): filled green when it is
/// <see cref="Good"/>, red digits on the dark plate when it is <see cref="Bad"/>. A changed number fades in over
/// <see cref="Motion.Fast"/> when motion is on; at rest nothing runs. Same as the WPF ValueToken.
/// </summary>
public sealed class ValueToken : Control
{
    /// <summary>How faint a changed number starts.</summary>
    public const double ChangeFrom = 0.35;

    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<ValueToken, string?>(nameof(Text));

    public static readonly StyledProperty<bool> GoodProperty = AvaloniaProperty.Register<ValueToken, bool>(nameof(Good));

    public static readonly StyledProperty<bool> BadProperty = AvaloniaProperty.Register<ValueToken, bool>(nameof(Bad));

    static ValueToken()
    {
        AffectsMeasure<ValueToken>(TextProperty);
        AffectsRender<ValueToken>(TextProperty, GoodProperty, BadProperty);
        TextProperty.Changed.AddClassHandler<ValueToken>((token, e) => token.Changed(e.GetOldValue<string?>()));
    }

    private CancellationTokenSource? _fade;

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public bool Good { get => GetValue(GoodProperty); set => SetValue(GoodProperty, value); }

    public bool Bad { get => GetValue(BadProperty); set => SetValue(BadProperty, value); }

    private double TokenWidth => Math.Max(MedalLayout.TokenMinWidth,
        MedalPainter.Text(this, Text ?? string.Empty, MedalLayout.TokenText, Brushes.Transparent).WidthIncludingTrailingWhitespace + (2 * MedalLayout.TokenPadding));

    protected override AutomationPeer OnCreateAutomationPeer() => new MedalPainter.NamedPeer(this, () => Text ?? string.Empty);

    protected override Size MeasureOverride(Size availableSize) =>
        string.IsNullOrEmpty(Text) ? default : new(TokenWidth + (2 * MedalLayout.Edge), MedalLayout.TokenHeight + (2 * MedalLayout.Edge));

    public override void Render(DrawingContext context)
    {
        if (Text is not { Length: > 0 } text)
        {
            return;
        }

        var box = new Rect((Bounds.Width - TokenWidth) / 2, (Bounds.Height - MedalLayout.TokenHeight) / 2, TokenWidth, MedalLayout.TokenHeight);
        var plate = MedalPainter.Brush(this, MedalLayout.PlateKey);
        MedalPainter.DrawPill(context, box, Good ? MedalPainter.Brush(this, "Positive") : plate, plate);
        var ink = MedalPainter.Brush(this, Good ? MedalLayout.FillTextKey : Bad ? "Negative" : MedalLayout.PlateTextKey);
        MedalPainter.DrawText(this, context, text, MedalLayout.TokenText, ink, new Point(Bounds.Width / 2, Bounds.Height / 2));
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _fade?.Cancel();
        base.OnDetachedFromVisualTree(e);
    }

    private void Changed(string? before)
    {
        if (string.IsNullOrEmpty(before) || string.IsNullOrEmpty(Text) || !IsEffectivelyVisible || !Motion.On)
        {
            return;
        }

        _fade?.Cancel();
        _fade = new CancellationTokenSource();
        Motion.FadeAsync(this, ChangeFrom, 1, Motion.Fast, _fade.Token).Forget("Value change");
    }
}
