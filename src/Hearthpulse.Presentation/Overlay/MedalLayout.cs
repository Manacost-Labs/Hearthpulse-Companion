using Hearthpulse.Core.Localization;

#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>What the player decided about an offered card by clicking its medal; None until the first click.</summary>
public enum PlayerMark
{
    None,
    Kept,
    Replaced,
}

/// <summary>One state of the medal, in units of its cell.</summary>
/// <param name="Radius">The dark plate under the letter.</param>
/// <param name="Middle">The height of the plate's centre in the cell.</param>
/// <param name="Letter">The letter's font size.</param>
/// <param name="Number">The number's font size.</param>
public sealed record MedalMetrics(double Radius, double Middle, double Letter, double Number);

/// <summary>
/// The grade medal and the value token as both overlays draw them: the grade is a letter over its number and nothing else
/// (owner, 2026-12-22). Filled with the tier's colour means "take this one"; dark with an arc, longer for a better letter,
/// means it is not the advice. The two differ in lightness and size, so they read without colour. One rule for the hero,
/// the trinket, the choice, the Arena pick and the mulligan. Used by <c>GradeMedal</c> and <c>ValueToken</c> of both UIs.
/// </summary>
public static class MedalLayout
{
    /// <summary>The cell every medal takes, whatever its state, so a row of them stands on one line.</summary>
    public const double Width = 112;

    /// <inheritdoc cref="Width"/>
    public const double Height = 104;

    /// <summary>The number's capsule: its height, the bottom it ends at, the room beside the number.</summary>
    public const double CapsuleHeight = 34;

    /// <inheritdoc cref="CapsuleHeight"/>
    public const double CapsuleBottom = 100;

    /// <inheritdoc cref="CapsuleHeight"/>
    public const double CapsulePadding = 13;

    /// <summary>The dark edge round anything filled, so it stands apart from the game's art.</summary>
    public const double Edge = 3;

    /// <summary>The arc's line.</summary>
    public const double ArcStroke = 5;

    /// <summary>How far outside the plate the ring of a kept card, or of the card under the mouse, goes.</summary>
    public const double Ring = 3;

    /// <summary>The radius of the round mark of the player's own choice, and the line of its sign.</summary>
    public const double MarkRadius = 13;

    /// <inheritdoc cref="MarkRadius"/>
    public const double MarkStroke = 3;

    /// <summary>The token: the height of its capsule, its least width, the room beside its text and the text's size.</summary>
    public const double TokenHeight = 38;

    /// <inheritdoc cref="TokenHeight"/>
    public const double TokenMinWidth = 46;

    /// <inheritdoc cref="TokenHeight"/>
    public const double TokenPadding = 14;

    /// <inheritdoc cref="TokenHeight"/>
    public const double TokenText = 24;

    /// <summary>
    /// Overlay scale past which medals and tokens stop growing: at the largest, 1.6, a medal as large again would lie on
    /// the card it grades.
    /// </summary>
    public const double MaxScale = 1.25;

    /// <summary>Half the height of a capital letter or digit of the display font, in shares of the font size.</summary>
    public const double HalfCapital = 0.35;

    /// <summary>Dark plates and edges; the same in every theme, as the tiers are.</summary>
    public const string PlateKey = "TierPlate";

    /// <summary>The number on a dark plate, and the ring under the mouse.</summary>
    public const string PlateTextKey = "TierPlateText";

    /// <summary>The letter and the number on a tier's fill.</summary>
    public const string FillTextKey = "TierFillText";

    /// <summary>The part of the ring the arc leaves.</summary>
    public const string TrackKey = "TierTrack";

    private static readonly MedalMetrics Taken = new(40, 44, 40, 24);
    private static readonly MedalMetrics Passed = new(35, 49, 34, 22);

    public static MedalMetrics Of(bool take) => take ? Taken : Passed;

    /// <summary>The share of the ring the arc covers: the better the letter, the longer; nothing without a letter.</summary>
    public static double Arc(string? letter) => letter switch
    {
        "S" => 1,
        "A" => 0.8,
        "B" => 0.62,
        "C" => 0.44,
        "D" => 0.26,
        "E" => 0.12,
        _ => 0,
    };

    /// <summary>What medals are scaled by on top of the overlay scale: 1 until <see cref="MaxScale"/>, less past it.</summary>
    public static double Zoom(double overlayScale) => overlayScale > MaxScale ? MaxScale / overlayScale : 1;

    /// <summary>The medal in words: "Grade A: 3.62, recommended"; without a letter, that there is no data.</summary>
    public static string Name(string? letter, string? value, bool take)
    {
        var grade = string.IsNullOrEmpty(letter) ? Loc.T("Overlay.Medal.NoData")
            : string.IsNullOrEmpty(value) ? Loc.F("Overlay.Medal.Letter", letter)
            : Loc.F("Overlay.Medal.Grade", letter, value);
        return take ? Loc.F("Overlay.Medal.Take", grade) : grade;
    }
}
