using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Collection;

namespace Hearthpulse.Tests;

/// <summary>
/// The game's set symbols of the Collection page (<see cref="SetSymbols"/>): which card data set has which hs-manacost
/// symbol, which sets have none, and that each symbol is bundled in both UIs.
/// </summary>
public sealed class SetSymbolsTests
{
    // The symbols hs-manacost.ru publishes (the owner's folder of 2026-12-17), without the game mode icons.
    private static readonly HashSet<string> Published = new(StringComparer.Ordinal)
    {
        "atticon", "atticon-miniset", "avicon", "avicon-miniset", "baricon", "baricon-miniset", "beicon", "beicon-miniset",
        "bgicon", "botbicon", "botbicon-miniset", "boticon", "bticon", "cataicon", "cataicon-miniset", "classicicon",
        "coreicon-even", "coreicon-odd", "dalicon", "dhiicon", "dmficon", "dmficon-miniset", "drgicon", "drgicon-miniset",
        "edricon", "edricon-miniset", "eventevergreenicon", "gangsicon", "gdbicon", "gdbicon-miniset", "gilicon", "gvgicon",
        "halloffameicon", "iccicon", "jailicon", "jailicon-miniset", "karaicon", "leticon", "loeicon", "looticon", "naxxicon",
        "ogicon", "poaicon", "pricon", "pricon-miniset", "rev-icon", "revicon-miniset", "rlkicon", "rlkicon-miniset",
        "schicon", "scicon", "scicon-miniset", "swicon", "swicon-miniset", "tgticon", "tlcicon", "tlcicon-miniset", "toyicon",
        "toyicon-miniset", "trlicon", "ttnicon", "ttnicon-miniset", "twisticon", "uldumicon", "ungicon", "wildicon", "wwicon",
        "wwicon-miniset",
    };

    [Theory]
    [InlineData("LEGACY", "classicicon")]
    [InlineData("EXPERT1", "classicicon")]
    [InlineData("VANILLA", "classicicon")]
    [InlineData("NAXX", "naxxicon")]
    [InlineData("GVG", "gvgicon")]
    [InlineData("ICECROWN", "iccicon")]
    [InlineData("BOOMSDAY", "boticon")]
    [InlineData("BLACK_TEMPLE", "bticon")]
    [InlineData("YEAR_OF_THE_DRAGON", "drgicon-miniset")]
    [InlineData("REVENDRETH", "rev-icon")]
    [InlineData("BATTLE_OF_THE_BANDS", "botbicon")]
    [InlineData("WHIZBANGS_WORKSHOP", "toyicon")]
    [InlineData("ISLAND_VACATION", "pricon")]
    [InlineData("SPACE", "gdbicon")]
    [InlineData("TIME_TRAVEL", "atticon")]
    [InlineData("CORE", "coreicon-even")]
    [InlineData("ESCAPEFROM_VIOLET_HOLD", "jailicon")]
    [InlineData("EVENT", "eventevergreenicon")]
    [InlineData("BE", "beicon")]
    [InlineData("HOF", "halloffameicon")]
    public void A_set_has_its_symbol(string set, string symbol) => Assert.Equal(symbol, SetSymbols.NameOf(set));

    [Fact]
    public void Every_known_set_but_two_has_a_symbol_and_every_symbol_is_published()
    {
        var without = CardSets.Known.Where(set => SetSymbols.NameOf(set) is null).Order(StringComparer.Ordinal);
        Assert.Equal(["BRM", "WONDERS"], without);
        Assert.All(SetSymbols.Sets, set => Assert.Contains(SetSymbols.NameOf(set)!, Published));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("BRM")]
    [InlineData("HERO_SKINS")]
    [InlineData("gvg")]
    [InlineData("SOME_FUTURE_SET")]
    public void A_set_without_a_symbol_has_no_asset(string? set)
    {
        Assert.Null(SetSymbols.NameOf(set));
        Assert.Null(SetSymbols.AssetPath(set));
    }

    [Fact]
    public void A_symbol_is_an_asset_of_the_app() => Assert.Equal("Assets/SetSymbols/gvgicon.png", SetSymbols.AssetPath("GVG"));

    [Theory]
    [InlineData("src/Hearthpulse.App/Assets/SetSymbols")]
    [InlineData("src/Hearthpulse.UI/Assets/SetSymbols")]
    public void Each_UI_bundles_exactly_the_mapped_symbols(string folder)
    {
        var mapped = SetSymbols.Sets.Select(set => SetSymbols.NameOf(set)!).Distinct().Order(StringComparer.Ordinal);
        var bundled = Directory.GetFiles(Path.Combine(RepoFiles.Root, folder), "*.png")
            .Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal);
        Assert.Equal(mapped, bundled);
    }
}
