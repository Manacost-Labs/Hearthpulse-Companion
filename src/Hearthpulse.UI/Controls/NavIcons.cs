using System.Collections.Concurrent;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Controls;

/// <summary>The sidebar's line icons (<see cref="NavIconData"/>, Tabler's 24 box), parsed once. Same as the WPF NavIcons.</summary>
public static class NavIcons
{
    public static Geometry Home { get; } = StreamGeometry.Parse(NavIconData.Home);
    public static Geometry Battlegrounds { get; } = StreamGeometry.Parse(NavIconData.Battlegrounds);
    public static Geometry Standard { get; } = StreamGeometry.Parse(NavIconData.Standard);
    public static Geometry Wild { get; } = StreamGeometry.Parse(NavIconData.Wild);
    public static Geometry Arena { get; } = StreamGeometry.Parse(NavIconData.Arena);
    public static Geometry Brawl { get; } = StreamGeometry.Parse(NavIconData.Brawl);
    public static Geometry History { get; } = StreamGeometry.Parse(NavIconData.History);
    public static Geometry Collection { get; } = StreamGeometry.Parse(NavIconData.Collection);
    public static Geometry Achievements { get; } = StreamGeometry.Parse(NavIconData.Achievements);
    public static Geometry Wrapped { get; } = StreamGeometry.Parse(NavIconData.Wrapped);
    public static Geometry Settings { get; } = StreamGeometry.Parse(NavIconData.Settings);

    private static readonly ConcurrentDictionary<string, Geometry?> PanelCache = new(StringComparer.Ordinal);

    /// <summary>An overlay panel's id (<c>PanelToggle.Id</c>) to its quick tile's line icon (<see cref="NavIconData.Panel"/>).</summary>
    public static IValueConverter PanelIcon { get; } = new FuncValueConverter<string?, Geometry?>(id =>
        id is null ? null : PanelCache.GetOrAdd(id, key => NavIconData.Panel(key) is { } data ? StreamGeometry.Parse(data) : null));
}
