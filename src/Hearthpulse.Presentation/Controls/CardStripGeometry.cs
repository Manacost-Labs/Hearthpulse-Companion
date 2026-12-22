#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Controls;
#else
namespace Hearthpulse.UI.Controls;
#endif

/// <summary>A card of a <c>CardStrip</c> in units: a 52 x 68 tile, its mana gem hanging 8 over the left top corner.</summary>
public static class CardStripGeometry
{
    public const double TileWidth = 52;

    public const double TileHeight = 68;

    /// <summary>How far the gem reaches past the tile, left and up.</summary>
    public const double Hang = 8;

    public const double Gem = 26;

    public const double Radius = 4;

    /// <summary>The card's whole height, the gem's overhang included.</summary>
    public const double Height = TileHeight + Hang;

    /// <summary>The part of the square art's width a tile shows, from its middle.</summary>
    public const double ArtShare = TileWidth / TileHeight;

    /// <summary>The row at <paramref name="itemHeight"/>; <paramref name="gap"/> is between tiles.</summary>
    public static StripLayout Layout(int count, double itemHeight, double gap)
    {
        var unit = itemHeight / Height;
        return new(count, TileWidth * unit, gap, Hang * unit);
    }
}
