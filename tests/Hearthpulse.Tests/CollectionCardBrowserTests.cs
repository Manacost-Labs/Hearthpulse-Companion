using System.Globalization;
using Hearthpulse.Core;
using Hearthpulse.Core.Collection;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Tests;

/// <summary>
/// The Collection page's card browser (docs/collection-page.md, "Cards") in the view model, on made-up data only: the
/// first tab, every card with its copies, the filters and their sum, the empty states, the names of the other language
/// and a language switch.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class CollectionCardBrowserTests
{
    public CollectionCardBrowserTests() => LocBindingTests.Headless.Run(() => Loc.Instance.SetLanguage(Loc.English));

    [Fact]
    public void The_page_opens_on_every_card_with_its_copies_and_the_sum_of_the_filter() => LocBindingTests.Headless.Run(() =>
    {
        var vm = Model();
        vm.SetCollection(CollectionPageFixture.Collection());
        vm.PageShown("Collection");

        // The first tab, in the page's format (Standard); the neutral cards by cost.
        Assert.True(vm.CollectionTabCards);
        Assert.True(vm.CollectionCardsShown);
        Assert.False(vm.CollectionSetsShown);
        Assert.Equal(["CA_C", "CA_R", "CA_E", "CA_L"], Ids(vm));

        // The copies a deck can use as the badge (the golden rare counts too); a missing card dimmed, its price in words.
        var common = vm.CollectionCardItems[0];
        Assert.Equal("×2", common.Badge);
        Assert.Equal(Loc.F("CollectionPage.Cards.Have", 2, 2), common.Caption);
        Assert.Equal(1, common.ArtOpacity);
        Assert.Equal("×2", vm.CollectionCardItems[1].Badge);
        Assert.Equal(Loc.F("CollectionPage.Cards.Have", 1, 2) + " · " + Loc.F("CollectionPage.Cards.Craft", 400), vm.CollectionCardItems[2].Caption);
        var legend = vm.CollectionCardItems[3];
        Assert.False(legend.HasBadge);
        Assert.Equal(Loc.T("CollectionPage.Item.Out") + " · " + Loc.F("CollectionPage.Cards.Craft", 1600), legend.Caption);
        Assert.Equal(MainViewModel.NotOwnedOpacity, legend.ArtOpacity);
        Assert.Equal(Loc.F("CollectionPage.Item.A11y", "Cataclysm Legend", legend.Caption), legend.A11y);

        // The sum: 3 of the 4 cards, 2,000 dust for the missing epic and the legendary.
        Assert.Equal(Loc.F("CollectionPage.OfTotal", 3, 4), vm.CollectionCardSum[0].Value);
        Assert.Equal(Loc.P("CollectionPage.Cards.Sum.Missing", 1), vm.CollectionCardSum[0].Detail);
        Assert.Equal(2000.ToString("N0", CultureInfo.CurrentCulture), vm.CollectionCardSum[1].Value);
        Assert.Equal(string.Empty, vm.CollectionCardSum[1].Detail);
        Assert.All(vm.CollectionCardSum, t => Assert.False(string.IsNullOrEmpty(t.Tip)));
        Assert.Equal(0.75, vm.CollectionCardSumFraction);
        Assert.Equal(Loc.P("CollectionPage.Cards.Count", 4), vm.CollectionCardCount);

        // Owned and Missing pick among the same cards; the sum stays the one of the other filters. Missing also keeps the
        // epic owned once of two.
        vm.CollectionCardsOwned = true;
        Assert.Equal(["CA_C", "CA_R", "CA_E"], Ids(vm));
        Assert.Equal(Loc.F("CollectionPage.OfTotal", 3, 4), vm.CollectionCardSum[0].Value);
        Assert.Equal(Loc.P("CollectionPage.Cards.Count", 3), vm.CollectionCardCount);
        vm.CollectionCardsMissing = true;
        Assert.Equal(["CA_E", "CA_L"], Ids(vm));

        // The page's format: All adds Wild and Classic, whose missing card no dust buys.
        vm.CollectionFilterAll = true;
        Assert.Equal(["VA_C", "CA_E", "CA_L"], Ids(vm));
        Assert.Equal(Loc.T("CollectionPage.Item.Out") + " · " + Loc.T("CollectionPage.Cards.Uncraftable"), vm.CollectionCardItems[0].Caption);
        Assert.Equal(Loc.F("CollectionPage.OfTotal", 4, 6), vm.CollectionCardSum[0].Value);
        Assert.Equal(Loc.P("CollectionPage.Set.Uncraftable", 2), vm.CollectionCardSum[1].Detail);

        // Every card owned in full: nothing to craft, said in words.
        vm.SetCollection(CollectionPageFixture.Collection(full: true));
        Assert.Empty(vm.CollectionCardItems);
        Assert.Equal(Loc.T("CollectionPage.Cards.None"), vm.CollectionCardsNone);
        Assert.Equal(string.Empty, vm.CollectionCardCount);
        vm.CollectionCardsAll = true;
        Assert.Equal(Loc.T("CollectionPage.Sum.Done"), vm.CollectionCardSum[0].Detail);
        Assert.Equal(Loc.T("CollectionPage.Sum.Done"), vm.CollectionCardSum[1].Value);
        Assert.False(vm.HasCollectionCardsNone);
    });

    [Fact]
    public void Class_set_cost_rarity_and_name_pick_the_cards_and_a_reset_keeps_the_format() => LocBindingTests.Headless.Run(() =>
    {
        var vm = Model();
        vm.SetCollection(CollectionPageFixture.Collection());
        vm.PageShown("Collection");
        Assert.False(vm.CollectionCardsFiltered);

        // Classes in the game's order after "All classes", the neutral cards last; a class without cards says so.
        Assert.Equal(["", "DEATHKNIGHT", "DEMONHUNTER", "DRUID", "HUNTER", "MAGE", "PALADIN", "PRIEST", "ROGUE", "SHAMAN", "WARLOCK", "WARRIOR", "NEUTRAL"],
            vm.CollectionCardClasses.Select(c => c.Key));
        Assert.Equal(0, vm.CollectionCardClassIndex);
        vm.CollectionCardClassIndex = 5;
        Assert.Empty(vm.CollectionCardItems);
        Assert.Equal(Loc.T("CollectionPage.Cards.None"), vm.CollectionCardsNone);
        Assert.Empty(vm.CollectionCardSum);
        Assert.True(vm.CollectionCardsFiltered);
        // A box handed a new list reports no pick for a moment: the class stays.
        vm.CollectionCardClassIndex = -1;
        Assert.Equal(5, vm.CollectionCardClassIndex);
        vm.CollectionCardClassIndex = vm.CollectionCardClasses.Count - 1;
        Assert.Equal(4, vm.CollectionCardItems.Count);
        Assert.False(vm.HasCollectionCardsNone);

        // The sets of the format, newest first, with their symbol; a set the next format lacks is let go.
        Assert.Equal(["", "CATACLYSM"], vm.CollectionCardSets.Select(s => s.Key));
        vm.CollectionFilterWild = true;
        Assert.Equal(["", "CATACLYSM", "TITANS"], vm.CollectionCardSets.Select(s => s.Key));
        Assert.Equal(CardSets.DisplayName("TITANS"), vm.CollectionCardSets[2].Label);
        Assert.Equal("TITANS", vm.CollectionCardSets[2].Set);
        vm.CollectionCardSetIndex = 2;
        Assert.Equal(["TI_C"], Ids(vm));
        vm.CollectionFilterStandard = true;
        Assert.Equal(0, vm.CollectionCardSetIndex);
        Assert.Equal(4, vm.CollectionCardItems.Count);

        // Mana: one cost at a time, 7 for that or more.
        vm.SetCollectionCardCost.Execute("3");
        Assert.Equal(["CA_E"], Ids(vm));
        Assert.Equal("3", vm.CollectionCardCosts.Single(c => c.Selected).Key);
        Assert.Equal(Loc.F("CollectionPage.Cards.Cost.More", 7), vm.CollectionCardCosts[^1].Label);
        vm.SetCollectionCardCost.Execute("7");
        Assert.Empty(vm.CollectionCardItems);
        vm.SetCollectionCardCost.Execute(string.Empty);
        Assert.Equal(string.Empty, vm.CollectionCardCosts.Single(c => c.Selected).Key);
        Assert.Equal(4, vm.CollectionCardItems.Count);

        // Rarity.
        Assert.Equal(["", "COMMON", "RARE", "EPIC", "LEGENDARY"], vm.CollectionCardRarities.Select(r => r.Key));
        vm.CollectionCardRarityIndex = 4;
        Assert.Equal(["CA_L"], Ids(vm));
        vm.CollectionCardRarityIndex = 0;

        // Name words in any order and case, every one of them found; clearing the search shows the cards again.
        vm.CollectionCardSearch = "  COMMON cataclysm ";
        Assert.Equal(["CA_C"], Ids(vm));
        Assert.True(vm.HasCollectionCardSearch);
        vm.CollectionCardSearch = string.Empty;
        Assert.False(vm.HasCollectionCardSearch);
        Assert.Equal(4, vm.CollectionCardItems.Count);

        // Reset: every filter of the browser back, the page's format kept.
        vm.CollectionFilterWild = true;
        vm.CollectionCardsMissing = true;
        vm.CollectionCardRarityIndex = 4;
        vm.SetCollectionCardCost.Execute("4");
        vm.CollectionCardSearch = "legend";
        Assert.Equal(["CA_L"], Ids(vm));
        vm.ResetCollectionCards.Execute(null);
        Assert.False(vm.CollectionCardsFiltered);
        Assert.True(vm.CollectionCardsAll);
        Assert.Equal((0, 0, 0), (vm.CollectionCardClassIndex, vm.CollectionCardSetIndex, vm.CollectionCardRarityIndex));
        Assert.Equal(string.Empty, vm.CollectionCardSearch);
        Assert.True(vm.CollectionFilterWild);
        Assert.Equal(5, vm.CollectionCardItems.Count);
    });

    [Fact]
    public void Without_a_collection_the_cards_tab_says_how_to_get_it() => LocBindingTests.Headless.Run(() =>
    {
        var vm = Model();
        vm.PageShown("Collection");

        Assert.Equal(Loc.T("CollectionPage.Cards.Empty.None"), vm.CollectionPageEmpty);
        Assert.False(vm.CollectionCardsShown);
        Assert.Empty(vm.CollectionCardItems);
        Assert.Empty(vm.CollectionCardSum);
        vm.Apply(LiveSnapshot.Empty with { HearthstoneRunning = true });
        Assert.Equal(Loc.T("CollectionPage.Cards.Empty.NotRead"), vm.CollectionPageEmpty);
        // The sets keep their own words.
        vm.CollectionTabSets = true;
        Assert.Equal(Loc.T("CollectionPage.Empty.NotRead"), vm.CollectionPageEmpty);
        vm.CollectionTabCards = true;

        // The collection read: every card; a saved one dims them all as the other tabs do.
        vm.SetCollection(CollectionPageFixture.Collection());
        Assert.True(vm.CollectionCardsShown);
        Assert.False(vm.HasCollectionPageEmpty);
        Assert.Equal(4, vm.CollectionCardItems.Count);
        vm.SetCollection(CollectionPageFixture.Collection(confirmed: false));
        Assert.Equal(DeckBuildView.SavedOpacity, vm.CollectionCardItems[0].ArtOpacity);
        Assert.Equal(MainViewModel.NotOwnedOpacity * DeckBuildView.SavedOpacity, vm.CollectionCardItems[3].ArtOpacity, 6);

        // No card data: the page's own state, never an empty grid.
        vm.SetCards(Hearthpulse.Core.Cards.CardDb.Empty);
        Assert.Equal(Loc.T("CollectionPage.Empty.NoCards"), vm.CollectionPageEmpty);
        Assert.False(vm.CollectionCardsShown);
        Assert.Empty(vm.CollectionCardItems);
    });

    [Fact]
    public void The_grid_keeps_its_list_when_the_cards_shown_stay_the_same() => LocBindingTests.Headless.Run(() =>
    {
        var vm = Model();
        vm.SetCollection(CollectionPageFixture.Collection());
        vm.PageShown("Collection");
        var items = vm.CollectionCardItems;

        // A status line that changes, a pick of the same filter, a trip to another tab: the same list, no new tiles.
        vm.Apply(LiveSnapshot.Empty with { HearthstoneRunning = true });
        vm.CollectionCardsAll = true;
        vm.SetCollectionCardCost.Execute(string.Empty);
        vm.CollectionTabSets = true;
        vm.CollectionTabCards = true;
        Assert.Same(items, vm.CollectionCardItems);

        // A filter and back: the same tiles in a new list.
        vm.CollectionCardsOwned = true;
        vm.CollectionCardsAll = true;
        Assert.NotSame(items, vm.CollectionCardItems);
        Assert.Equal(items.Count, vm.CollectionCardItems.Count);
        Assert.All(items.Zip(vm.CollectionCardItems), pair => Assert.Same(pair.First, pair.Second));
    });

    [Fact]
    public void Cards_are_found_by_the_names_of_the_other_language_once_they_are_loaded() => LocBindingTests.Headless.Run(() =>
    {
        var russian = new TaskCompletionSource<IReadOnlyDictionary<string, string>>();
        var asked = new List<string>();
        var vm = Model();
        vm.LoadCardNames = (locale, _) =>
        {
            asked.Add(locale);
            return locale == "ruRU" ? russian.Task : Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
        };
        vm.SetCollection(CollectionPageFixture.Collection());
        vm.PageShown("Collection");

        // The card data is English: only the Russian names are asked for.
        Assert.Equal(["ruRU"], asked);
        vm.CollectionCardSearch = "ёлочная легенда";
        Assert.Empty(vm.CollectionCardItems);

        russian.SetResult(new Dictionary<string, string>(StringComparer.Ordinal) { ["CA_L"] = "Ёлочная легенда", ["CA_C"] = "Обычная" });
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.Equal(["CA_L"], Ids(vm));
        // The card data's names still find the card, and the tile keeps them.
        vm.CollectionCardSearch = "cataclysm legend";
        Assert.Equal(["CA_L"], Ids(vm));
        Assert.Equal("Cataclysm Legend", vm.CollectionCardItems[0].Name);

        // A new count of a new collection keeps the names; nothing is asked again.
        vm.SetCollection(CollectionPageFixture.Collection(confirmed: false));
        vm.CollectionCardSearch = "елочная";
        Assert.Equal(["CA_L"], Ids(vm));
        Assert.Equal(["ruRU"], asked);
    });

    [Fact]
    public void A_language_switch_renames_the_lists_and_the_tiles() => LocBindingTests.Headless.Run(() =>
    {
        var vm = Model();
        vm.SetCollection(CollectionPageFixture.Collection());
        vm.PageShown("Collection");
        vm.CollectionCardClassIndex = vm.CollectionCardClasses.Count - 1;

        Loc.Instance.SetLanguage(Loc.Russian);
        try
        {
            Assert.Equal("Все классы", vm.CollectionCardClasses[0].Label);
            Assert.Equal("Нейтральный", vm.CollectionCardClasses[^1].Label);
            Assert.Equal(vm.CollectionCardClasses.Count - 1, vm.CollectionCardClassIndex);
            Assert.Equal("Есть 2 из 2", vm.CollectionCardItems[0].Caption);
            Assert.Equal("4 карты", vm.CollectionCardCount);
            Assert.Equal("Есть в коллекции", vm.CollectionCardSum[0].Label);
        }
        finally
        {
            Loc.Instance.SetLanguage(Loc.English);
        }

        Assert.Equal(Loc.F("CollectionPage.Cards.Have", 2, 2), vm.CollectionCardItems[0].Caption);
    });

    private static List<string> Ids(MainViewModel vm) => [.. vm.CollectionCardItems.Select(c => c.CardId)];

    private static MainViewModel Model()
    {
        var history = TestHistory.At(Path.Combine(AppPaths.Root, $"hp-collection-cards-{Guid.NewGuid():N}.db"));
        var vm = new MainViewModel(history, new AppSettings(), TestDataFolder.App) { Background = BackgroundWork.Inline, CollectionReadable = true };
        vm.SetCards(CollectionPageFixture.Cards);
        return vm;
    }
}
