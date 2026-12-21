using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;

namespace Hearthpulse.UI.Infrastructure;

/// <summary>
/// A set's expansion symbol on an <see cref="Image"/> (<c>i:SetSymbol.Set="{Binding Set}"</c>): the picture of
/// <c>Assets/SetSymbols</c> that <see cref="SetSymbols"/> names for the set, decoded once and kept. The image stays
/// hidden for a set without one, so its tile shows the name alone.
/// </summary>
public static class SetSymbol
{
    private static readonly ConcurrentDictionary<string, Bitmap?> Loaded = new(StringComparer.Ordinal);

    public static readonly AttachedProperty<string?> SetProperty =
        AvaloniaProperty.RegisterAttached<Image, string?>("Set", typeof(SetSymbol));

    static SetSymbol() => SetProperty.Changed.AddClassHandler<Image>((image, e) => Apply(image, e.NewValue as string));

    public static string? GetSet(Image image) => image.GetValue(SetProperty);
    public static void SetSet(Image image, string? value) => image.SetValue(SetProperty, value);

    private static void Apply(Image image, string? set)
    {
        var symbol = SetSymbols.AssetPath(set) is { } path ? Loaded.GetOrAdd(path, Load) : null;
        image.Source = symbol;
        image.IsVisible = symbol is not null;
    }

    /// <summary>The picture, or null (logged) when the asset cannot be read.</summary>
    private static Bitmap? Load(string path)
    {
        try
        {
            using var stream = AssetLoader.Open(new Uri($"avares://Hearthpulse.UI/{path}"));
            return new Bitmap(stream);
        }
        catch (Exception ex) when (ex is IOException or FileNotFoundException or InvalidOperationException or ArgumentException)
        {
            Diag.Error($"Set symbol {path} unreadable", ex);
            return null;
        }
    }
}
