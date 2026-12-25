using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace Hearthpulse.UI.Overlay;

/// <summary>
/// Text that lies on the game's own board: light letters with a dark line round them instead of a panel behind. Same as the
/// WPF OutlinedText.
/// </summary>
public sealed class OutlinedText : Control
{
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<OutlinedText, string?>(nameof(Text));

    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<OutlinedText, double>(nameof(Size), 13);

    public static readonly StyledProperty<IBrush> InkProperty = AvaloniaProperty.Register<OutlinedText, IBrush>(nameof(Ink), Brushes.White);

    public static readonly StyledProperty<int> LinesProperty = AvaloniaProperty.Register<OutlinedText, int>(nameof(Lines), 1);

    public static readonly StyledProperty<bool> DisplayProperty = AvaloniaProperty.Register<OutlinedText, bool>(nameof(Display));

    static OutlinedText()
    {
        AffectsMeasure<OutlinedText>(TextProperty, SizeProperty, LinesProperty, DisplayProperty);
        AffectsRender<OutlinedText>(TextProperty, SizeProperty, InkProperty, LinesProperty, DisplayProperty);
    }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    public IBrush Ink { get => GetValue(InkProperty); set => SetValue(InkProperty, value); }

    /// <summary>The most lines the text takes; what does not fit ends in an ellipsis.</summary>
    public int Lines { get => GetValue(LinesProperty); set => SetValue(LinesProperty, value); }

    /// <summary>Set in the display font, for a number.</summary>
    public bool Display { get => GetValue(DisplayProperty); set => SetValue(DisplayProperty, value); }

    protected override AutomationPeer OnCreateAutomationPeer() => new MedalPainter.NamedPeer(this, () => Text ?? string.Empty);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Laid(availableSize.Width) is not { } laid)
        {
            return default;
        }

        return new(Math.Min(availableSize.Width, Math.Ceiling(laid.WidthIncludingTrailingWhitespace + CardRowLayout.Outline) + 1), laid.Height);
    }

    public override void Render(DrawingContext context)
    {
        if (Laid(Bounds.Width) is { } laid)
        {
            MedalPainter.DrawOutlined(this, context, laid, Ink, new Point(CardRowLayout.Outline / 2, 0));
        }
    }

    private FormattedText? Laid(double width)
    {
        if (Text is not { Length: > 0 } text)
        {
            return null;
        }

        var family = Display && this.TryFindResource("DisplayFont", ActualThemeVariant, out var found) && found is FontFamily font ? font : TextElement.GetFontFamily(this);
        var laid = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(family, FontStyle.Normal, FontWeight.SemiBold), Size, Ink)
        {
            MaxLineCount = Lines,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        if (!double.IsInfinity(width))
        {
            laid.MaxTextWidth = Math.Max(1, width - CardRowLayout.Outline);
        }

        return laid;
    }
}
