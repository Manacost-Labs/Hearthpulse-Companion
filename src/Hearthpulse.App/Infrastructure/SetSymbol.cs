using System.Collections.Concurrent;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.App.Infrastructure;

/// <summary>
/// A set's expansion symbol on an <see cref="Image"/> (<c>i:SetSymbol.Set="{Binding Set}"</c>): the picture of
/// <c>Assets/SetSymbols</c> that <see cref="SetSymbols"/> names for the set, decoded once and kept. The image stays
/// collapsed for a set without one, so its tile shows the name alone.
/// </summary>
public static class SetSymbol
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Loaded = new(StringComparer.Ordinal);

    public static readonly DependencyProperty SetProperty = DependencyProperty.RegisterAttached("Set", typeof(string), typeof(SetSymbol),
        new PropertyMetadata(null, (d, e) => Apply(d, e.NewValue as string)));

    public static string? GetSet(DependencyObject d) => (string?)d.GetValue(SetProperty);
    public static void SetSet(DependencyObject d, string? value) => d.SetValue(SetProperty, value);

    private static void Apply(DependencyObject target, string? set)
    {
        if (target is not Image image)
        {
            return;
        }

        var symbol = SetSymbols.AssetPath(set) is { } path ? Loaded.GetOrAdd(path, Load) : null;
        image.Source = symbol;
        image.Visibility = symbol is null ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>The frozen picture, or null (logged) when the resource cannot be read.</summary>
    private static ImageSource? Load(string path)
    {
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri($"pack://application:,,,/Hearthpulse;component/{path}", UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or InvalidOperationException or UriFormatException)
        {
            Diag.Error($"Set symbol {path} unreadable", ex);
            return null;
        }
    }
}
