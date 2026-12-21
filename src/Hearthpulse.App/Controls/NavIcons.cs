using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Hearthpulse.App.Infrastructure;

namespace Hearthpulse.App.Controls;

/// <summary>
/// The sidebar's icons (Graphite, owner's round 10): the game's own mode and library icons (Assets/Nav, 48 px PNGs of
/// the Hearthstone artwork, notice in THIRD-PARTY-NOTICES.txt), loaded once and frozen, and Settings' line icon
/// (<see cref="NavIconData"/>). A nav item's Tag is one of them; its template shows a picture through
/// <see cref="Picture"/> and a line icon through <see cref="Line"/>. Same as the Avalonia NavIcons.
/// </summary>
public static class NavIcons
{
    private static readonly Lazy<ImageSource> HomeImage = Load("home");
    private static readonly Lazy<ImageSource> BattlegroundsImage = Load("battlegrounds");
    private static readonly Lazy<ImageSource> StandardImage = Load("standard");
    private static readonly Lazy<ImageSource> WildImage = Load("wild");
    private static readonly Lazy<ImageSource> ArenaImage = Load("arena");
    private static readonly Lazy<ImageSource> BrawlImage = Load("brawl");
    private static readonly Lazy<ImageSource> HistoryImage = Load("history");
    private static readonly Lazy<ImageSource> CollectionImage = Load("collection");
    private static readonly Lazy<ImageSource> AchievementsImage = Load("achievements");
    private static readonly Lazy<ImageSource> WrappedImage = Load("wrapped");

    public static ImageSource Home => HomeImage.Value;
    public static ImageSource Battlegrounds => BattlegroundsImage.Value;
    public static ImageSource Standard => StandardImage.Value;
    public static ImageSource Wild => WildImage.Value;
    public static ImageSource Arena => ArenaImage.Value;
    public static ImageSource Brawl => BrawlImage.Value;
    public static ImageSource History => HistoryImage.Value;
    public static ImageSource Collection => CollectionImage.Value;
    public static ImageSource Achievements => AchievementsImage.Value;
    public static ImageSource Wrapped => WrappedImage.Value;
    public static Geometry Settings { get; } = Parse(NavIconData.Settings);
    public static Geometry Overlay { get; } = Parse(NavIconData.Overlay);
    public static Geometry Feedback { get; } = Parse(NavIconData.Feedback);

    /// <summary>A nav item's Tag to its picture (null for a line icon).</summary>
    public static IValueConverter Picture { get; } = new TagConverter(typeof(ImageSource));

    /// <summary>A nav item's Tag to its line icon (null for a picture).</summary>
    public static IValueConverter Line { get; } = new TagConverter(typeof(Geometry));

    private static Lazy<ImageSource> Load(string name) => new(() =>
    {
        var image = new BitmapImage(new Uri($"pack://application:,,,/Hearthpulse;component/Assets/Nav/nav-{name}.png"));
        image.Freeze();
        return image;
    });

    private static Geometry Parse(string data)
    {
        var geometry = Geometry.Parse(data);
        geometry.Freeze();
        return geometry;
    }

    private sealed class TagConverter(Type type) : IValueConverter
    {
        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
            value is not null && type.IsInstanceOfType(value) ? value : null;

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
