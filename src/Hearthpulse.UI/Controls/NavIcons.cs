using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Controls;

/// <summary>
/// The sidebar's icons (Graphite, owner's round 10): the game's own mode and library icons (Assets/Nav, 48 px PNGs of
/// the Hearthstone artwork, notice in THIRD-PARTY-NOTICES.txt), loaded once, and Settings' line icon
/// (<see cref="NavIconData"/>). A nav item's Tag is one of them; its template shows a picture through
/// <see cref="Picture"/> and a line icon through <see cref="Line"/>. Same as the WPF NavIcons.
/// </summary>
public static class NavIcons
{
    private static readonly Lazy<IImage> HomeImage = Load("home");
    private static readonly Lazy<IImage> BattlegroundsImage = Load("battlegrounds");
    private static readonly Lazy<IImage> StandardImage = Load("standard");
    private static readonly Lazy<IImage> WildImage = Load("wild");
    private static readonly Lazy<IImage> ArenaImage = Load("arena");
    private static readonly Lazy<IImage> BrawlImage = Load("brawl");
    private static readonly Lazy<IImage> HistoryImage = Load("history");
    private static readonly Lazy<IImage> CollectionImage = Load("collection");
    private static readonly Lazy<IImage> AchievementsImage = Load("achievements");
    private static readonly Lazy<IImage> WrappedImage = Load("wrapped");

    public static IImage Home => HomeImage.Value;
    public static IImage Battlegrounds => BattlegroundsImage.Value;
    public static IImage Standard => StandardImage.Value;
    public static IImage Wild => WildImage.Value;
    public static IImage Arena => ArenaImage.Value;
    public static IImage Brawl => BrawlImage.Value;
    public static IImage History => HistoryImage.Value;
    public static IImage Collection => CollectionImage.Value;
    public static IImage Achievements => AchievementsImage.Value;
    public static IImage Wrapped => WrappedImage.Value;
    public static Geometry Settings { get; } = StreamGeometry.Parse(NavIconData.Settings);
    public static Geometry Overlay { get; } = StreamGeometry.Parse(NavIconData.Overlay);
    public static Geometry Feedback { get; } = StreamGeometry.Parse(NavIconData.Feedback);

    /// <summary>A nav item's Tag to its picture (null for a line icon).</summary>
    public static IValueConverter Picture { get; } = new FuncValueConverter<object?, IImage?>(tag => tag as IImage);

    /// <summary>A nav item's Tag to its line icon (null for a picture).</summary>
    public static IValueConverter Line { get; } = new FuncValueConverter<object?, Geometry?>(tag => tag as Geometry);

    private static Lazy<IImage> Load(string name) =>
        new(() => new Bitmap(AssetLoader.Open(new Uri($"avares://Hearthpulse.UI/Assets/Nav/nav-{name}.png"))));
}
