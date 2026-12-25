#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Controls;
#else
namespace Hearthpulse.UI.Controls;
#endif

/// <summary>
/// A final place's lane (<c>PlaceLane</c>): a bar as long as the place's share of the games, the heroes of its latest games
/// standing on it. While the most common place fits a portrait per game the lanes show every game; past that the length
/// keeps the share and the latest games stand on it.
/// </summary>
public static class PlaceLaneGeometry
{
    /// <summary>The room between two portraits.</summary>
    public const double Gap = 4;

    /// <param name="count">The games that ended on this place.</param>
    /// <param name="most">The games of the most common place.</param>
    /// <param name="room">The lane's width.</param>
    /// <param name="size">A portrait's side.</param>
    public static double Length(int count, int most, double room, double size)
    {
        if (count <= 0 || most <= 0 || room <= 0)
        {
            return 0;
        }

        var step = Math.Min(size + Gap, (room + Gap) / most);
        return Math.Min(room, Math.Max(size, (count * step) - Gap));
    }

    /// <summary>How many portraits stand on a lane of <paramref name="length"/>.</summary>
    public static int Shown(int count, double length, double size) => Math.Min(count, (int)((length + Gap + 0.01) / (size + Gap)));
}
