using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Documents;
using System.Windows.Media;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// Text that lies on the game's own board: light letters with a dark line round them instead of a panel behind. Same as the
/// Avalonia OutlinedText.
/// </summary>
public sealed class OutlinedText : FrameworkElement
{
    public static readonly DependencyProperty TextProperty = Register<string?>(nameof(Text), null);

    public static readonly DependencyProperty SizeProperty = Register(nameof(Size), 13d);

    public static readonly DependencyProperty InkProperty = Register<Brush>(nameof(Ink), Brushes.White);

    public static readonly DependencyProperty LinesProperty = Register(nameof(Lines), 1);

    public static readonly DependencyProperty DisplayProperty = Register(nameof(Display), false);

    public string? Text { get => (string?)GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    public Brush Ink { get => (Brush)GetValue(InkProperty); set => SetValue(InkProperty, value); }

    /// <summary>The most lines the text takes; what does not fit ends in an ellipsis.</summary>
    public int Lines { get => (int)GetValue(LinesProperty); set => SetValue(LinesProperty, value); }

    /// <summary>Set in the display font, for a number.</summary>
    public bool Display { get => (bool)GetValue(DisplayProperty); set => SetValue(DisplayProperty, value); }

    private static DependencyProperty Register<T>(string name, T fallback) => DependencyProperty.Register(name, typeof(T), typeof(OutlinedText),
        new FrameworkPropertyMetadata(fallback, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    protected override AutomationPeer OnCreateAutomationPeer() => new MedalPainter.NamedPeer(this, () => Text ?? string.Empty);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (string.IsNullOrEmpty(Text))
        {
            return default;
        }

        var laid = Laid(availableSize.Width);
        return new(Math.Min(availableSize.Width, Math.Ceiling(laid.WidthIncludingTrailingWhitespace + CardRowLayout.Outline) + 1), laid.Height);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (!string.IsNullOrEmpty(Text))
        {
            MedalPainter.DrawOutlined(this, drawingContext, Laid(ActualWidth), Ink, new Point(CardRowLayout.Outline / 2, 0));
        }
    }

    private FormattedText Laid(double width)
    {
        var family = Display ? TryFindResource("DisplayFont") as FontFamily ?? TextFont.Family : TextElement.GetFontFamily(this);
        var laid = new FormattedText(Text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(family, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
            Size, Ink, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxLineCount = Lines, Trimming = TextTrimming.CharacterEllipsis };
        if (!double.IsInfinity(width))
        {
            laid.MaxTextWidth = Math.Max(1, width - CardRowLayout.Outline);
        }

        return laid;
    }
}
