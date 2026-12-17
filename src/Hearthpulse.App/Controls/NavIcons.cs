using System.Collections.Concurrent;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Controls;

/// <summary>The sidebar's line icons (<see cref="NavIconData"/>, Tabler's 24 box), parsed once and frozen. Same as the Avalonia NavIcons.</summary>
public static class NavIcons
{
    public static Geometry Home { get; } = Parse(NavIconData.Home);
    public static Geometry Battlegrounds { get; } = Parse(NavIconData.Battlegrounds);
    public static Geometry Standard { get; } = Parse(NavIconData.Standard);
    public static Geometry Wild { get; } = Parse(NavIconData.Wild);
    public static Geometry Arena { get; } = Parse(NavIconData.Arena);
    public static Geometry Brawl { get; } = Parse(NavIconData.Brawl);
    public static Geometry History { get; } = Parse(NavIconData.History);
    public static Geometry Collection { get; } = Parse(NavIconData.Collection);
    public static Geometry Achievements { get; } = Parse(NavIconData.Achievements);
    public static Geometry Wrapped { get; } = Parse(NavIconData.Wrapped);
    public static Geometry Settings { get; } = Parse(NavIconData.Settings);

    /// <summary>An overlay panel's id (<c>PanelToggle.Id</c>) to its quick tile's line icon (<see cref="NavIconData.Panel"/>).</summary>
    public static IValueConverter PanelIcon { get; } = new PanelIconConverter();

    private static Geometry Parse(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }

    private sealed class PanelIconConverter : IValueConverter
    {
        private readonly ConcurrentDictionary<string, Geometry?> _cache = new(StringComparer.Ordinal);

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is string id ? _cache.GetOrAdd(id, key => NavIconData.Panel(key) is { } data ? Parse(data) : null) : null;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
