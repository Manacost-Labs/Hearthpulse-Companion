using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Media;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// Section heading (Graphite, the mockup's card captions), as in WPF: an optional accent glyph inline before a semibold
/// title in the UI font, no cookie, no rule; the centered variant (the share pictures) keeps the rules on both sides.
/// A title longer than the width (compact) ends in an ellipsis, with the whole title as the tooltip.
/// </summary>
public sealed class Ornament : Control
{
    public static readonly StyledProperty<string> TextProperty = AvaloniaProperty.Register<Ornament, string>(nameof(Text), string.Empty);

    public static readonly StyledProperty<double> SizeProperty = AvaloniaProperty.Register<Ornament, double>(nameof(Size), 11.0);

    public static readonly StyledProperty<bool> CenteredProperty = AvaloniaProperty.Register<Ornament, bool>(nameof(Centered));

    public static readonly StyledProperty<string> IconProperty = AvaloniaProperty.Register<Ornament, string>(nameof(Icon), string.Empty);

    /// <summary>The tooltip is the cut title, set here (not from XAML).</summary>
    private bool _ownTip;

    // The whole title and what it was made from; the title cut to _cutWidth (null until a narrow width asks for it).
    private FormattedText? _full;
    private string _fullText = string.Empty;
    private Typeface _fullFace;
    private double _fullSize;
    private IBrush? _fullBrush;
    private FormattedText? _cut;
    private double _cutWidth;

    static Ornament()
    {
        AffectsRender<Ornament>(TextProperty, SizeProperty, CenteredProperty, IconProperty);
        AffectsMeasure<Ornament>(TextProperty, SizeProperty, IconProperty);
    }

    public string Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public double Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }

    public bool Centered { get => GetValue(CenteredProperty); set => SetValue(CenteredProperty, value); }

    /// <summary>Material Design Icons glyph shown before the title (empty for none).</summary>
    public string Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }

    private bool Large => Size >= 13;

    /// <summary>The glyph's size: a little over the title's, so it reads as the title's mark.</summary>
    private double IconSize => Math.Round(Size + 3);

    /// <summary>Where the title starts: after the glyph when there is an icon.</summary>
    private double TextLeft => Icon.Length > 0 ? IconSize + 8 : 0;

    /// <summary>"BATTLEGROUNDS RATING" reads as "Battlegrounds rating"; mixed-case text is kept.</summary>
    private static string SentenceCase(string text)
    {
        if (text.Length == 0 || text.Any(char.IsLower))
        {
            return text;
        }

        var lower = text.ToLower(CultureInfo.CurrentCulture);
        return char.ToUpper(lower[0], CultureInfo.CurrentCulture) + lower[1..];
    }

    private FontFamily Font(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is FontFamily family ? family : FontFamily.Default;

    private FontFamily? _titleFamily;
    private Typeface _titleFace;

    /// <summary>
    /// The title's semibold UI typeface, or the default family's where the UI family has no such face (the bundled Inter
    /// is registered by the app, not in a bare host): a FormattedText would throw on a face it cannot build.
    /// </summary>
    private Typeface TitleFace()
    {
        var family = Font("UiFont");
        if (!ReferenceEquals(family, _titleFamily))
        {
            var face = new Typeface(family, FontStyle.Normal, FontWeight.SemiBold);
            _titleFace = FontManager.Current.TryGetGlyphTypeface(face, out _) ? face : new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold);
            _titleFamily = family;
        }

        return _titleFace;
    }

    /// <summary>
    /// The whole title, built again only when its text, typeface, size or brush (a theme change) differs: measure,
    /// arrange and render ask for it on every layout pass.
    /// </summary>
    private FormattedText Format()
    {
        var text = Text ?? string.Empty;
        var face = TitleFace();
        var size = Large ? Size + 1 : Size + 0.5;
        var brush = ThemeBrushes.Get(Large ? "Text" : "Muted");
        if (_full is null || !string.Equals(text, _fullText, StringComparison.Ordinal) || face != _fullFace || !size.Equals(_fullSize)
            || !ReferenceEquals(brush, _fullBrush))
        {
            (_fullText, _fullFace, _fullSize, _fullBrush) = (text, face, size, brush);
            _full = New();
            _cut = null;
        }

        return _full;
    }

    private FormattedText New() =>
        new(SentenceCase(_fullText), CultureInfo.CurrentCulture, FlowDirection.LeftToRight, _fullFace, _fullSize, _fullBrush);

    /// <summary>
    /// The title is drawn, not a TextBlock: the peer gives it to UI Automation as a heading (level 2, a card's heading
    /// under the page title; <c>AutomationProperties.HeadingLevel</c> on the element overrides it).
    /// </summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new OrnamentAutomationPeer(this);

    protected override Size MeasureOverride(Size availableSize)
    {
        var text = Format();
        var iconWidth = TextLeft;
        var width = double.IsInfinity(availableSize.Width) ? iconWidth + text.Width : availableSize.Width;
        return new Size(width, Math.Max(Math.Ceiling(text.Height) + 4, Icon.Length > 0 ? IconSize : 0));
    }

    /// <summary>The title cut to <paramref name="width"/> with an ellipsis (one line) when it is wider.</summary>
    private FormattedText Format(double width)
    {
        var text = Format();
        if (!(width > 0 && text.Width > width))
        {
            return text;
        }

        if (_cut is null || !width.Equals(_cutWidth))
        {
            _cut = New();
            _cut.MaxTextWidth = width;
            _cut.MaxLineCount = 1;
            _cut.Trimming = TextTrimming.CharacterEllipsis;
            _cutWidth = width;
        }

        return _cut;
    }

    /// <summary>
    /// The room the title has: the width less the icon, or the rules' diamonds when centered.
    /// </summary>
    private double TitleRoom(double width) => Centered ? width - 40 : width - TextLeft;

    protected override Size ArrangeOverride(Size finalSize)
    {
        // The tooltip says the whole title only while it is cut; a tooltip set from XAML is left alone.
        var cut = Format().Width > TitleRoom(finalSize.Width);
        if (cut && (_ownTip || ToolTip.GetTip(this) is null))
        {
            ToolTip.SetTip(this, SentenceCase(Text ?? string.Empty));
            _ownTip = true;
        }
        else if (!cut && _ownTip)
        {
            ToolTip.SetTip(this, null);
            _ownTip = false;
        }

        return base.ArrangeOverride(finalSize);
    }

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var text = Format(TitleRoom(w));
        var mid = Bounds.Height / 2;
        var gold = ThemeBrushes.Get("Accent");

        if (Centered)
        {
            var trim = ThemeBrushes.Get("GoldTrim");
            var left = (w - text.Width) / 2;
            context.DrawText(text, new Point(left, mid - (text.Height / 2)));

            // Mirror the left rule so both diamonds sit next to the title and the lines fade outwards.
            var leftEnd = left - 10;
            using (context.PushTransform(Matrix.CreateScale(-1, 1) * Matrix.CreateTranslation(leftEnd, 0)))
            {
                Wave.Draw(context, trim, gold, 0, leftEnd, mid);
            }

            Wave.Draw(context, trim, gold, left + text.Width + 10, w, mid);
            return;
        }

        var x = 0.0;
        if (Icon.Length > 0)
        {
            var d = IconSize;
            var glyph = new FormattedText(Icon, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                new Typeface(Font("IconFont")), d, gold);
            context.DrawText(glyph, new Point((d - glyph.Width) / 2, mid - (glyph.Height / 2)));
            x = TextLeft;
        }

        context.DrawText(text, new Point(x, mid - (text.Height / 2)));
    }

    private sealed class OrnamentAutomationPeer(Ornament owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(Ornament);

        protected override string? GetNameCore() =>
            base.GetNameCore() is { Length: > 0 } name ? name : SentenceCase(owner.Text ?? string.Empty);

        protected override int GetHeadingLevelCore() => base.GetHeadingLevelCore() is > 0 and var level ? level : 2;

        protected override bool IsContentElementCore() => true;

        protected override bool IsControlElementCore() => true;
    }
}
