using Hearthpulse.Core.Battlegrounds;
#if HEARTHPULSE_WPF
namespace Hearthpulse.App.Overlay;
#else
namespace Hearthpulse.UI.Overlay;
#endif

/// <summary>What a minion token draws, bottom up (<see cref="TokenGeometry.PartsOf"/>).</summary>
public enum TokenPart
{
    TauntShield,
    Portrait,
    StealthMist,
    Frame,
    GoldenFrame,
    RebornRing,
    ShieldBubble,
    WindGusts,
    MegaGusts,
    LegendaryDragon,
    Frozen,
    Immune,
    Silenced,
    Elusive,
    Trigger,
    DeathrattleMark,
    TierShield,
    AttackGem,
    HealthDrop,
    PoisonVial,
    VenomVial,
}

/// <summary>A box in the token's cell, in units.</summary>
public readonly record struct TokenBox(double X, double Y, double Width, double Height);

/// <summary>How much larger than in the cell a token draws its numbers and the gems under them.</summary>
public readonly record struct TokenZoom(double Number, double Gem);

/// <summary>
/// A minion as the game draws it on the board, in an 88 x 120 unit cell (any size of that aspect scales it).
/// The boxes are the ones tools/bgtokens/cut_keyword_effects.py prints for the pictures it cuts (Assets/BgKeywords); the
/// portrait follows buildbgframe: the art fills the frame's slot plus <see cref="ApertureMargin"/>, centred at 0.50 / 0.46,
/// and the slot's mask (the slot grown 2 frame pixels) cuts it.
/// </summary>
public static class TokenGeometry
{
    public const double Width = 88;

    public const double Height = 120;

    /// <summary>The frame's slot, the bounds of its flood fill (frame pixels / 3): the script's --masks prints them.</summary>
    public static readonly TokenBox Aperture = new(46 / 3.0, 70 / 3.0, 172 / 3.0, 233 / 3.0);

    /// <summary>The golden frame's slot: the same metal turned gold, so the same slot.</summary>
    public static readonly TokenBox GoldenAperture = new(46 / 3.0, 70 / 3.0, 172 / 3.0, 233 / 3.0);

    /// <summary>How far the art runs past the slot on each side, units (buildbgframe's 3 frame pixels).</summary>
    public const double ApertureMargin = 1;

    /// <summary>Where the art sits on the source picture: centred across, a little above the middle down.</summary>
    public const double ArtCentreX = 0.50;

    public const double ArtCentreY = 0.46;

    public static readonly TokenBox Cell = new(0, 0, Width, Height);

    public static readonly TokenBox Attack = new(7.74, 73.88, 25.57, 27.19);

    public static readonly TokenBox Health = new(56.35, 65.70, 22.28, 33.28);

    /// <summary>The tier shield's canvas: the shield 27 high from the top, tier 7's last star hanging below it.</summary>
    public static readonly TokenBox Tier = new(31.39, -0.08, 25.21, 29.60);

    public static readonly TokenBox Vial = new(37.75, 102.10, 12.5, 16.8);

    /// <summary>The Deathrattle mark on the frame's lower rim, centred on (44, 107); the poison vial takes its place.</summary>
    public static readonly TokenBox Deathrattle = new(36, 101.12, 16, 11.75);

    /// <summary>Where the attack and health numbers are centred: the gem's middle and the drop's round part.</summary>
    public static readonly (double X, double Y) AttackNumber = (23.0, 89.6);

    public static readonly (double X, double Y) HealthNumber = (66.4, 89.2);

    /// <summary>History fits seven 64 px tokens in a row. At that size the regular three-digit stats are only 6 px
    /// type. Use the space beside the portrait, leaving a gap between the numbers even at their maximum width.</summary>
    public static double NumberZoom(double height) => height <= 64 ? 1.65 : 1;

    /// <summary>The numbers and gems of a <c>MinionToken</c> of this height.</summary>
    public static TokenZoom ZoomOf(double height) => new(NumberZoom(height), height <= 64 ? 1.32 : 1);

    /// <summary>The same in a <c>BoardStrip</c>, whose rows of up to 100 px are read across a page: "137" stays near 11 px type.</summary>
    public static TokenZoom StripZoomOf(double height) => height is > 64 and <= 100 ? new(1.38, 1.2) : ZoomOf(height);

    /// <summary>Grow the gem around its number, keeping the adjacent icon and the whole portrait in place.</summary>
    public static TokenBox GemAt(TokenBox box, (double X, double Y) centre, double height) => Grow(box, centre, ZoomOf(height).Gem);

    /// <summary><paramref name="box"/> grown <paramref name="zoom"/> times around <paramref name="centre"/>.</summary>
    public static TokenBox Grow(TokenBox box, (double X, double Y) centre, double zoom) => zoom == 1
        ? box
        : new(centre.X + ((box.X - centre.X) * zoom), centre.Y + ((box.Y - centre.Y) * zoom), box.Width * zoom, box.Height * zoom);

    /// <summary>The dark outline round a number, as the game draws it.</summary>
    public const double NumberOutline = 2.6;

    /// <summary>The outline's width at <paramref name="scale"/> (token height / 120): never under 2 pixels on screen.</summary>
    public static double NumberOutlineAt(double scale) => scale > 0 ? Math.Max(NumberOutline, 2 / scale) : NumberOutline;

    /// <summary>The theme brush a number of <paramref name="tone"/> is filled with.</summary>
    public static string BrushKey(StatTone tone) => tone switch
    {
        StatTone.Buffed => "KeywordStatBuffed",
        StatTone.Damaged => "KeywordStatDamaged",
        _ => "KeywordStatPlain",
    };

    public const string OutlineKey = "KeywordStatOutline";

    public static TokenBox ApertureOf(bool golden) => golden ? GoldenAperture : Aperture;

    /// <summary>Where the portrait is drawn: the slot plus <see cref="ApertureMargin"/> each side.</summary>
    public static TokenBox PortraitBox(bool golden)
    {
        var slot = ApertureOf(golden);
        return new(slot.X - ApertureMargin, slot.Y - ApertureMargin, slot.Width + (2 * ApertureMargin), slot.Height + (2 * ApertureMargin));
    }

    /// <summary>
    /// The part of an art picture of <paramref name="artWidth"/> x <paramref name="artHeight"/> (already without its white
    /// margins) that fills <see cref="PortraitBox"/>: scaled to fill, centred at <see cref="ArtCentreX"/> /
    /// <see cref="ArtCentreY"/>, in the art's own units, never past its edges.
    /// </summary>
    public static TokenBox ArtSource(double artWidth, double artHeight, bool golden)
    {
        var target = PortraitBox(golden);
        var zoom = Math.Max(target.Width / artWidth, target.Height / artHeight);
        var width = target.Width / zoom;
        var height = target.Height / zoom;
        return new((artWidth - width) * ArtCentreX, (artHeight - height) * ArtCentreY, width, height);
    }

    /// <summary>The widest a number may be: past it (four signs, "2.1B") it shrinks rather than leave its gem.</summary>
    public const double NumberMaxWidth = 21;

    public static readonly TokenBox Trigger = new(35, 96, 18, 22);

    /// <summary>The font size of a number (units): smaller as it grows longer.</summary>
    public static double NumberSize(string text) => text.Length switch
    {
        <= 1 => 15,
        2 => 14,
        3 => 11.5,
        _ => 9.5,
    };

    /// <summary>Mino's layer order, with the Tavern tier above the dragon and the numbers above all effects.</summary>
    public static IReadOnlyList<TokenPart> PartsOf(MinionFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        var parts = new List<TokenPart>(12);
        void Add(FaceMarks mark, TokenPart part)
        {
            if (face.Has(mark))
            {
                parts.Add(part);
            }
        }

        Add(FaceMarks.Taunt, TokenPart.TauntShield);
        parts.Add(TokenPart.Portrait);
        parts.Add(face.Golden ? TokenPart.GoldenFrame : TokenPart.Frame);
        Add(FaceMarks.Stealth, TokenPart.StealthMist);
        if (face.Has(FaceMarks.MegaWindfury))
        {
            parts.Add(TokenPart.MegaGusts);
        }
        else
        {
            Add(FaceMarks.Windfury, TokenPart.WindGusts);
        }

        Add(FaceMarks.DivineShield, TokenPart.ShieldBubble);
        Add(FaceMarks.Reborn, TokenPart.RebornRing);
        Add(FaceMarks.Legendary, TokenPart.LegendaryDragon);
        Add(FaceMarks.Frozen, TokenPart.Frozen);
        Add(FaceMarks.Immune, TokenPart.Immune);
        Add(FaceMarks.Silenced, TokenPart.Silenced);
        Add(FaceMarks.Elusive, TokenPart.Elusive);

        // These three icons share the lower rim. Keep the existing vial priority.
        if (face.Has(FaceMarks.Poisonous))
        {
            parts.Add(TokenPart.PoisonVial);
        }
        else if (face.Has(FaceMarks.Venomous))
        {
            parts.Add(TokenPart.VenomVial);
        }
        else if (face.Has(FaceMarks.Deathrattle))
        {
            parts.Add(TokenPart.DeathrattleMark);
        }
        else
        {
            Add(FaceMarks.Trigger, TokenPart.Trigger);
        }

        if (face.Tier is >= 1 and <= 7)
        {
            parts.Add(TokenPart.TierShield);
        }

        parts.Add(TokenPart.AttackGem);
        parts.Add(TokenPart.HealthDrop);
        return parts;
    }
}
