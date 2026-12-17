namespace Hearthpulse.Core;

/// <summary>
/// The shape of the interface on top of its colours: corner style and density (Settings, Appearance). Both theme files
/// define the same radius and padding tokens (<c>RadiusSmall</c>, <c>RadiusMedium</c>, <c>RadiusLarge</c>,
/// <c>CardPadding</c>); a look replaces their values. The built-in shape is Graphite's: square plates, 2 px on small pills
/// (sharp corners); the rounded look brings back the old radii.
/// </summary>
public sealed record ThemeLook(bool SharpCorners, bool Dense)
{
    public const string Rounded = "Rounded";
    public const string Sharp = "Sharp";
    public const string Comfortable = "Comfortable";
    public const string Compact = "Compact";

    public static ThemeLook Default { get; } = new(true, false);

    public static ThemeLook FromSettings(AppSettings settings) =>
        new(settings.CornerStyle != Rounded, settings.Density == Compact);

    public bool IsDefault => SharpCorners && !Dense;

    /// <summary>The value of a shape token under this look, or null when the token keeps its built-in value.</summary>
    public double? Token(string key) => key switch
    {
        "RadiusSmall" when !SharpCorners => 4,
        "RadiusMedium" when !SharpCorners => 8,
        "RadiusLarge" when !SharpCorners => 12,
        "CardPadding" when Dense => 12,
        _ => null,
    };

    /// <summary>The shape tokens a look can change.</summary>
    public static IReadOnlyList<string> Tokens { get; } = ["RadiusSmall", "RadiusMedium", "RadiusLarge", "CardPadding"];
}
