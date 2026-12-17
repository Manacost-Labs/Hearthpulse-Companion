namespace Hearthpulse.Core.Cards;

/// <summary>
/// The game's expansion symbols beside the set names of the Collection page (docs/collection-page.md): which card data
/// set shows which picture of <c>Assets/SetSymbols</c> (both UIs). The pictures are Blizzard artwork as hs-manacost.ru
/// publishes it, supplied by the owner like the mode icons (THIRD-PARTY-NOTICES.txt); hs-manacost's file names are kept
/// ("symbols-gvgicon.png" -> <c>gvgicon.png</c>). A set without a symbol shows its name alone.
/// </summary>
public static class SetSymbols
{
    /// <summary>The folder of the pictures under each UI's <c>Assets</c>.</summary>
    public const string Folder = "SetSymbols";

    // Card data set code -> hs-manacost's symbol name. Not here, so no symbol: BRM (hs-manacost has none) and WONDERS
    // (Caverns of Time, none either). CORE is the current year's Core set: the scarab of 2026 ("coreicon-even"; the
    // raptor of 2025 is "coreicon-odd"). Galakrond's Awakening is the Descent of Dragons symbol on a card, as hs-manacost
    // marks a mini-set. The Legacy sets and the Classic format share the Classic symbol.
    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["LEGACY"] = "classicicon",
        ["EXPERT1"] = "classicicon",
        ["VANILLA"] = "classicicon",
        ["HOF"] = "halloffameicon",
        ["NAXX"] = "naxxicon",
        ["GVG"] = "gvgicon",
        ["TGT"] = "tgticon",
        ["LOE"] = "loeicon",
        ["OG"] = "ogicon",
        ["KARA"] = "karaicon",
        ["GANGS"] = "gangsicon",
        ["UNGORO"] = "ungicon",
        ["ICECROWN"] = "iccicon",
        ["LOOTAPALOOZA"] = "looticon",
        ["GILNEAS"] = "gilicon",
        ["BOOMSDAY"] = "boticon",
        ["TROLL"] = "trlicon",
        ["DALARAN"] = "dalicon",
        ["ULDUM"] = "uldumicon",
        ["DRAGONS"] = "drgicon",
        ["YEAR_OF_THE_DRAGON"] = "drgicon-miniset",
        ["DEMON_HUNTER_INITIATE"] = "dhiicon",
        ["BLACK_TEMPLE"] = "bticon",
        ["SCHOLOMANCE"] = "schicon",
        ["DARKMOON_FAIRE"] = "dmficon",
        ["THE_BARRENS"] = "baricon",
        ["STORMWIND"] = "swicon",
        ["ALTERAC_VALLEY"] = "avicon",
        ["THE_SUNKEN_CITY"] = "scicon",
        ["REVENDRETH"] = "rev-icon",
        ["PATH_OF_ARTHAS"] = "poaicon",
        ["RETURN_OF_THE_LICH_KING"] = "rlkicon",
        ["BATTLE_OF_THE_BANDS"] = "botbicon",
        ["TITANS"] = "ttnicon",
        ["WILD_WEST"] = "wwicon",
        ["WHIZBANGS_WORKSHOP"] = "toyicon",
        ["ISLAND_VACATION"] = "pricon",
        ["SPACE"] = "gdbicon",
        ["EMERALD_DREAM"] = "edricon",
        ["THE_LOST_CITY"] = "tlcicon",
        ["TIME_TRAVEL"] = "atticon",
        ["CORE"] = "coreicon-even",
        ["CATACLYSM"] = "cataicon",
        ["ESCAPEFROM_VIOLET_HOLD"] = "jailicon",
        ["EVENT"] = "eventevergreenicon",
        ["BE"] = "beicon",
    };

    /// <summary>The set codes that have a symbol.</summary>
    public static IReadOnlyCollection<string> Sets => Names.Keys;

    /// <summary>hs-manacost's name of the set's symbol ("gvgicon"), or null for a set without one.</summary>
    public static string? NameOf(string? set) => set is not null && Names.TryGetValue(set, out var name) ? name : null;

    /// <summary>The picture's path under a UI's assets ("Assets/SetSymbols/gvgicon.png"), or null for a set without one.</summary>
    public static string? AssetPath(string? set) => NameOf(set) is { } name ? $"Assets/{Folder}/{name}.png" : null;
}
