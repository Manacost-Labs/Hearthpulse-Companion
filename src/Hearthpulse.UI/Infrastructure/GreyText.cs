using Avalonia;
using Avalonia.Media;

namespace Hearthpulse.UI.Infrastructure;

/// <summary>
/// Grey-scale text smoothing a style can set (<c>i:GreyText.IsEnabled</c>): Avalonia's TextOptions.TextRenderingMode is
/// set by methods, not a property a Setter reaches. Sub-pixel smoothing draws a thin stem in amber and blue fringes, so a
/// muted "1-2" read amber beside a grey "0-2"; WPF draws those numbers grey.
/// </summary>
public static class GreyText
{
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<Visual, bool>("IsEnabled", typeof(GreyText));

    static GreyText() => IsEnabledProperty.Changed.AddClassHandler<Visual>((visual, e) =>
        TextOptions.SetTextRenderingMode(visual, e.NewValue is true ? TextRenderingMode.Antialias : TextRenderingMode.Unspecified));

    public static bool GetIsEnabled(Visual visual) => visual.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(Visual visual, bool value) => visual.SetValue(IsEnabledProperty, value);
}
