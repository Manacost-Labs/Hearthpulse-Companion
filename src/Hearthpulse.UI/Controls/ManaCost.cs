using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// Card cost badge: Hearthstone's mana gem (Assets/mana-gem.png, cut from a card render by
/// tools/mana/extract_mana_gem.py) with the cost as a white digit in a thick dark outline, as on a card. An empty
/// <see cref="Text"/> draws the gem alone.
/// The gem fills the smaller side of the control and the digit scales with it.
/// </summary>
public sealed class ManaCost : Control
{
    private static readonly Lazy<Bitmap> Gem = new(() => new Bitmap(AssetLoader.Open(new Uri("avares://Hearthpulse.UI/Assets/mana-gem.png"))));
    private static readonly IBrush Outline = new ImmutableSolidColorBrush(Color.FromRgb(0x05, 0x05, 0x08));

    public static readonly StyledProperty<string> TextProperty = AvaloniaProperty.Register<ManaCost, string>(nameof(Text), string.Empty);

    static ManaCost()
    {
        AffectsRender<ManaCost>(TextProperty);
    }

    public ManaCost() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.HighQuality);

    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    private static FontFamily Font(Control owner, string key) =>
        owner.TryFindResource(key, owner.ActualThemeVariant, out var value) && value is FontFamily family ? family : FontFamily.Default;

    public override void Render(DrawingContext context)
    {
        var d = Math.Min(Bounds.Width, Bounds.Height);
        if (d <= 0)
        {
            return;
        }

        Draw(context, this, Text, (Bounds.Width - d) / 2, (Bounds.Height - d) / 2, d);
    }

    /// <summary>The badge drawn by another control (<see cref="CardStrip"/>): <paramref name="d"/> wide with its corner at <paramref name="x"/>, <paramref name="y"/>.</summary>
    internal static void Draw(DrawingContext context, Control owner, string text, double x, double y, double d)
    {
        context.DrawImage(Gem.Value, new Rect(x, y, d, d));
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var digit = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(Font(owner, "DisplayFont"), FontStyle.Normal, FontWeight.SemiBold),
            d * (text.Length > 1 ? 0.54 : 0.62), Brushes.White);
        if (digit.BuildGeometry(new Point(x + ((d - digit.Width) / 2), y + ((d - digit.Height) / 2))) is not { } glyphs)
        {
            return;
        }

        // Stroke first, then fill on top, so the outline sits outside the glyph instead of eating into it.
        context.DrawGeometry(null, new Pen(Outline, Math.Max(2, d * 0.2), lineJoin: PenLineJoin.Round), glyphs);
        context.DrawGeometry(Brushes.White, null, glyphs);
    }
}
