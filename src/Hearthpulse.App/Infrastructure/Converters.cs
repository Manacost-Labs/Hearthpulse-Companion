using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearthpulse.App.Main.Match;
using Hearthpulse.App.Overlay;

namespace Hearthpulse.App.Infrastructure;

/// <summary>Compares a layout width in device-independent units with a XAML breakpoint.</summary>
public sealed class WidthBelow : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double width && parameter is string text && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var threshold) && width < threshold;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// An angle in degrees to a frozen turn. A binding on a RotateTransform inside a template has no element to read its data
/// from while the template is built, and WPF logs an error for it.
/// </summary>
public sealed class Turned : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var turn = new RotateTransform(value is double angle ? angle : 0);
        turn.Freeze();
        return turn;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Visible when the value is truthy: true, non-zero, non-empty, non-null. Parameter "!" inverts.</summary>
public sealed class VisibleWhen : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var visible = DisplayRules.Truthy(value) ^ (parameter as string == "!");
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Maps keys (tier letters, rarities, results) to theme brushes (<see cref="DisplayRules.BrushKey"/>).</summary>
public sealed class KeyBrush : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Application.Current.TryFindResource(DisplayRules.BrushKey(value?.ToString(), parameter)) as Brush ?? Brushes.Gray;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// A mode icon's name ("arena", "standard": Assets/ModeIcons/mode-&lt;name&gt;.png) to its picture, made once and frozen;
/// null for an empty name, so the image keeps its size and shows nothing.
/// </summary>
public sealed class ModeArtImage : IValueConverter
{
    private static readonly Dictionary<string, ImageSource> Cache = new(StringComparer.Ordinal);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string { Length: > 0 } name)
        {
            return null;
        }

        if (!Cache.TryGetValue(name, out var image))
        {
            var bitmap = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/Hearthpulse;component/Assets/ModeIcons/mode-" + name + ".png"));
            bitmap.Freeze();
            Cache[name] = image = bitmap;
        }

        return image;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Placement (1-8) or signed number to positive/negative/muted brush (<see cref="DisplayRules.SignKey"/>).</summary>
public sealed class SignBrush : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Application.Current.TryFindResource(DisplayRules.SignKey(value, parameter)) as Brush ?? Brushes.Gray;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>A number to a uniform scale, for overlay marks scaled on top of their row (the tavern's marks); none at 1.</summary>
public sealed class ZoomTransform : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double zoom and > 0 && Math.Abs(zoom - 1) > 0.0005 ? new ScaleTransform(zoom, zoom) : Transform.Identity;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>0..1 fraction to a width; parameter is the full width.</summary>
public sealed class FractionWidth : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => DisplayRules.FractionWidth(value, parameter);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>A card picture to the margins that leave its card alone in a 225 x 315 box (<see cref="LibraryLayout.CardMargin"/>).</summary>
public sealed class CardCrop : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not BitmapSource { PixelWidth: > 0 } picture)
        {
            return default(Thickness);
        }

        var (left, top, right, bottom) = LibraryLayout.CardMargin(picture.PixelWidth, picture.PixelHeight);
        return new Thickness(-left, -top, -right, -bottom);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
