using System.Globalization;
using Avalonia;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Hearthpulse.UI.Main.Match;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.UI.Infrastructure;

/// <summary>Looks up theme brushes by key from the running application.</summary>
public static class ThemeBrushes
{
    public static IBrush Get(string key) =>
        Application.Current is { } app && app.TryGetResource(key, app.ActualThemeVariant, out var value) && value is IBrush brush
            ? brush
            : Brushes.Gray;
}

/// <summary>True when the value is truthy: true, non-zero, non-empty, non-null. Parameter "!" inverts.</summary>
/// <summary>
/// A local image file to a bitmap decoded to <see cref="Width"/> pixels wide; null for no file or one that cannot be
/// read. Used for the Brawl article's cover, which <c>ManacostArticles</c> downloads into the API cache folder.
/// </summary>
public sealed class LocalImage : IValueConverter
{
    private const int Width = 640;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string { Length: > 0 } path || !File.Exists(path))
        {
            return null;
        }

        try
        {
            using var stream = File.OpenRead(path);
            return Avalonia.Media.Imaging.Bitmap.DecodeToWidth(stream, Width);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            Hearthpulse.Core.Diag.Info("cover image unreadable: " + ex.Message);
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// A mode icon's name ("arena", "standard": Assets/ModeIcons/mode-&lt;name&gt;.png) to its picture, loaded once; null for
/// an empty name, so the image keeps its size and shows nothing.
/// </summary>
public sealed class ModeArtImage : IValueConverter
{
    private static readonly Dictionary<string, Avalonia.Media.Imaging.Bitmap> Cache = new(StringComparer.Ordinal);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string { Length: > 0 } name)
        {
            return null;
        }

        if (!Cache.TryGetValue(name, out var image))
        {
            using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Hearthpulse.UI/Assets/ModeIcons/mode-" + name + ".png"));
            Cache[name] = image = new Avalonia.Media.Imaging.Bitmap(stream);
        }

        return image;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

public sealed class Truthy : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        DisplayRules.Truthy(value) ^ (parameter as string == "!");

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>Maps keys (tier letters, rarities, results) to theme brushes (<see cref="DisplayRules.BrushKey"/>).</summary>
public sealed class KeyBrush : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        ThemeBrushes.Get(DisplayRules.BrushKey(value?.ToString(), parameter));

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>
/// Placement (1-8) or signed number to positive/negative/muted brush (<see cref="DisplayRules.SignKey"/>). A numeric
/// parameter is the top-N cutoff for placements; "text" makes zero use the normal text colour instead of muted.
/// </summary>
public sealed class SignBrush : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        ThemeBrushes.Get(DisplayRules.SignKey(value, parameter));

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>0..1 fraction to a width; parameter is the full width.</summary>
public sealed class FractionWidth : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => DisplayRules.FractionWidth(value, parameter);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>A number to a uniform scale, for a row that is scaled on top of the overlay (the pick badges); no transform at 1.</summary>
public sealed class ZoomTransform : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is double zoom and > 0 && Math.Abs(zoom - 1) > 0.0005 ? new Avalonia.Media.ScaleTransform(zoom, zoom) : null;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>A number to a left margin, for items placed at an x offset inside an overlapping panel.</summary>
public sealed class LeftMargin : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        new Thickness(value is IConvertible c ? c.ToDouble(CultureInfo.InvariantCulture) : 0, 0, 0, 0);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>A card picture to the margins that leave its card alone in a 225 x 315 box (<see cref="LibraryLayout.CardMargin"/>).</summary>
public sealed class CardCrop : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not Bitmap { PixelSize.Width: > 0 } picture)
        {
            return default(Thickness);
        }

        var (left, top, right, bottom) = LibraryLayout.CardMargin(picture.PixelSize.Width, picture.PixelSize.Height);
        return new Thickness(-left, -top, -right, -bottom);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
