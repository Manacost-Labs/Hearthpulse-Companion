#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>
/// How large the Battlegrounds Library opens under its button, in overlay units (the surface is 1080 over the player's
/// overlay scale high). Its place is the field right of the table; the game draws the table by the screen's height, so the
/// field is wide on 16:9 and none on 4:3.
/// </summary>
public static class LibraryLayout
{
    /// <summary>The panel at its full width: two cards side by side, 114 wide each.</summary>
    public const double Wide = 265;

    /// <summary>The narrowest panel, in units of a 1080 high screen: two cards of 95.</summary>
    public const double Narrow = 212;

    /// <summary>The panel's top under its button, from the panel's own top: the button is 44 high and 10 clear of it.</summary>
    public const double UnderButtons = 54;

    /// <summary>The hub's margin from the screen's top.</summary>
    public const double HubTop = 10;

    /// <summary>The margin the hub keeps from the screen's right edge, and the panel from the table.</summary>
    public const double Side = 12;

    /// <summary>From the middle of the screen to the table's right edge, in units of a 1080 high screen.</summary>
    private const double TableHalf = 683;

    /// <summary>The End Turn button's top, in units of a 1080 high screen: a panel over the table ends above it.</summary>
    private const double EndTurnTop = 448;

    /// <summary>What a panel beside the table leaves under it.</summary>
    private const double Bottom = 36;

    /// <summary>
    /// The open Library's size: beside the table down to the screen's bottom, or, where the field is too narrow for two
    /// cards (4:3, 16:10), over the table's edge and down to the End Turn button only (<c>Short</c>).
    /// </summary>
    public static (double Width, double Height, bool Short) Size(double surfaceWidth, double surfaceHeight)
    {
        if (surfaceWidth <= 0 || surfaceHeight <= 0)
        {
            return (Wide, 1080 - Bottom - HubTop - UnderButtons, false);
        }

        var unit = surfaceHeight / 1080;
        var field = (surfaceWidth / 2) - (TableHalf * unit) - Side;
        return field >= Math.Min(Narrow, Narrow * unit)
            ? (Math.Min(Wide, field), surfaceHeight - Bottom - HubTop - UnderButtons, false)
            : (Narrow, Math.Max(PanelLayout.FitFloor, (EndTurnTop * unit) - HubTop - UnderButtons), true);
    }

    /// <summary>
    /// How far a card's picture reaches past the 225 x 315 of the card itself: the two sources leave different margins,
    /// HearthstoneJSON's renders (256 x 388) wide ones, the site's (256 x 352) narrow ones.
    /// </summary>
    public static (double Left, double Top, double Right, double Bottom) CardMargin(double pixelWidth, double pixelHeight) =>
        pixelHeight > pixelWidth * 1.45 ? (10, 32, 21, 41) : (5.5, 4.6, 4.6, 3.7);

    /// <summary>The padding round the Library's content: less in a narrow panel.</summary>
    public static double Padding(double width) => width < Wide ? 8 : 12;

    /// <summary>A tier shield in a row of <paramref name="tiers"/> across the panel, with room for the chosen one's plate.</summary>
    public static double Shield(double width, int tiers) =>
        Math.Clamp(Math.Floor((width - (2 * Padding(width))) / Math.Max(1, tiers) * 0.8), 14, 28);
}
