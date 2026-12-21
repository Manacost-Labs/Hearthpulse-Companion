using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Collection;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Pages;

namespace Hearthpulse.Desktop;

/// <summary>Render-check scenes of the Collection page (docs/collection-page.md).</summary>
internal static partial class OffscreenRenderer
{
    /// <summary>
    /// <c>HEARTHPULSE_RENDER_ONLY=collectionpage</c>: the Collection page on the data copy's own <c>collection.json</c> and
    /// <c>cosmetics.json</c> (the owner asked for frames of their data; the PNGs stay out of the repository): the card
    /// browser in 1000 px frames (its grid builds the rows in sight only) once the card renders in sight are in -
    /// <c>main-collection-cards</c>, owned and missing (<c>-cards-owned</c>, <c>-cards-missing</c>), a search in the other
    /// language in Wild (<c>-cards-search</c>), a class and a cost (<c>-cards-class</c>), no card left (<c>-cards-none</c>),
    /// halfway down (<c>-cards-scrolled</c>), the large card of a tile (<c>-cards-hover</c>), at the 1040 px minimum width
    /// (<c>-cards-narrow</c>) and compact at 420 (<c>-cards-compact</c>); each other tab (<c>main-collection-sets</c>,
    /// <c>-skins</c>, <c>-coins</c>, <c>-backs</c>), the golden copies turned on by the scene's own switch
    /// (<c>-sets-golden</c>), the sets in English (<c>-sets-en</c>), the compact layout at 420 (<c>-sets-compact</c>,
    /// <c>-backs-compact</c>); then the states on the made-up data of <see cref="CosmeticsScene"/>: <c>-none</c>,
    /// <c>-cards-empty</c> (the card browser without a collection), <c>-saved</c>, <c>-notread</c>, <c>-nocosmetics</c>,
    /// <c>-unsupported</c>, <c>-readingoff</c> (reading the client turned off), <c>-nocards</c>. Tall frames hold the whole
    /// page; the card backs show their largest group; the window's size and the session's data come back afterwards.
    /// </summary>
    private static async Task RenderCollectionPageAsync(Window main, MainView view, AppHost host, string folder)
    {
        var collection = new CollectionStore(AppPaths.Collection).Load();
        var cosmetics = new CosmeticsStore(AppPaths.Cosmetics).Load();
        var model = host.Main;
        var (width, height) = (main.Width, main.Height);
        view.ShowPage("Collection");

        async Task Shot(string name, double tall = 2600)
        {
            main.Height = tall;
            await Task.Delay(1500);
            Dispatcher.UIThread.RunJobs();
            await Save(main, Path.Combine(folder, $"main-collection-{name}.png"));
        }

        async Task CardShot(string name, double tall = 1000)
        {
            main.Height = tall;
            await Task.Delay(1500);
            Dispatcher.UIThread.RunJobs();
            var deadline = DateTime.UtcNow.AddSeconds(40);
            while ((CardRender.InFlight > 0 || CardArt.InFlight > 0) && DateTime.UtcNow < deadline)
            {
                await Task.Delay(250);
                Dispatcher.UIThread.RunJobs();
            }

            await Task.Delay(500);
            Dispatcher.UIThread.RunJobs();
            await Save(main, Path.Combine(folder, $"main-collection-{name}.png"));
        }

        async Task Cards()
        {
            model.ShowCollectionTab("Cards");
            await CardShot("cards");
            model.CollectionCardsOwned = true;
            await CardShot("cards-owned");
            model.CollectionCardsMissing = true;
            await CardShot("cards-missing");

            // The other language's names come from HearthstoneJSON: the search finds nothing until they are in.
            model.CollectionCardsAll = true;
            model.CollectionFilterWild = true;
            model.CollectionCardSearch = host.Cards.Locale == "enUS" ? "дракон" : "dragon";
            for (var deadline = DateTime.UtcNow.AddSeconds(30); model.CollectionCardItems.Count == 0 && DateTime.UtcNow < deadline;)
            {
                await Task.Delay(250);
                Dispatcher.UIThread.RunJobs();
            }

            await CardShot("cards-search");
            model.ResetCollectionCards.Execute(null);
            model.CollectionCardClassIndex = model.CollectionCardClasses.ToList().FindIndex(c => c.Key == "MAGE");
            model.SetCollectionCardCost.Execute("7");
            await CardShot("cards-class");
            model.CollectionCardSearch = "zzzz";
            await CardShot("cards-none");
            model.ResetCollectionCards.Execute(null);
            model.CollectionFilterStandard = true;

            var page = view.GetVisualDescendants().OfType<CollectionPage>().FirstOrDefault();
            if (page?.Content is ScrollViewer scroll)
            {
                main.Height = 1000;
                Dispatcher.UIThread.RunJobs();
                scroll.Offset = new Vector(0, Math.Max(0, scroll.Extent.Height - scroll.Viewport.Height) / 2);
                await CardShot("cards-scrolled");
                scroll.Offset = default;
            }

            if (page?.FindControl<ItemsControl>("CardGrid") is { } grid && model.CollectionCardItems.Count > 2 && CardPreviewHost.For(main) is { } preview)
            {
                var third = model.CollectionCardItems[2].CardId;
                await CardArt.GetFirstAsync(ArtKind.Card, third);
                Dispatcher.UIThread.RunJobs();
                if (preview.ShowFirst(grid, c => CardPreview.GetCardId(c) == third))
                {
                    await CardShot("cards-hover");
                    preview.Hide();
                }
            }

            main.Width = 1040;
            await CardShot("cards-narrow");
            main.Width = 420;
            await CardShot("cards-compact", 1600);
            main.Width = width;
        }

        if (collection is null && cosmetics is null)
        {
            Console.WriteLine("collectionpage: no collection.json or cosmetics.json in the data folder, own-data frames skipped");
        }
        else
        {
            model.SetCollection(collection);
            model.SetCosmetics(cosmetics);
            await Cards();
            foreach (var tab in MainViewModel.CollectionTabs.Where(t => t != "Cards"))
            {
                model.ShowCollectionTab(tab);
                if (tab == "Backs" && model.CollectionBackGroups.Count > 0)
                {
                    // A frame of one back says little: the group with the most backs.
                    model.SetCollectionBackGroup.Execute(model.CollectionBackGroups
                        .OrderByDescending(g => int.TryParse(g.Label[(g.Label.LastIndexOf('/') + 1)..], NumberStyles.Integer, CultureInfo.CurrentCulture, out var n) ? n : 0).First().Key);
                }

                await Shot(tab.ToLowerInvariant(), tab switch { "Sets" => 1700, "Coins" => 1800, _ => 2600 });
            }

            model.ShowCollectionTab("Sets");
            model.CollectionGoldenShown = true;
            await Shot("sets-golden", 1700);
            model.CollectionGoldenShown = CollectionFinish.GoldenVerified;
            var language = Loc.Instance.Language;
            Loc.Instance.SetLanguage(Loc.English);
            await Shot("sets-en", 1700);
            Loc.Instance.SetLanguage(language);

            main.Width = 420;
            await Shot("sets-compact", 3900);
            model.ShowCollectionTab("Backs");
            await Shot("backs-compact", 3600);
            main.Width = width;
        }

        // The states, on made-up data.
        if (CosmeticsScene.Build(host.Cards, confirmed: false) is { } saved)
        {
            model.ShowCollectionTab("Sets");
            model.SetCollection(null);
            model.SetCosmetics(null);
            await Shot("none", 900);
            model.ShowCollectionTab("Cards");
            await Shot("cards-empty", 900);
            model.ShowCollectionTab("Sets");
            model.SetCollection(saved.Collection);
            await Shot("saved", 1700);
            model.SetCollection(null);
            model.Apply(LiveSnapshot.Empty with { HearthstoneRunning = true });
            await Shot("notread", 900);
            model.SetCollection(saved.Collection);
            model.ShowCollectionTab("Coins");
            await Shot("nocosmetics", 900);
            model.Apply(LiveSnapshot.Empty);
            model.ShowCollectionTab("Sets");
            model.CollectionReadable = false;
            model.SetCollection(null);
            await Shot("unsupported", 900);
            model.CollectionReadable = true;
            // Reading the game client turned off (Settings → Data): the page says so and where to turn it back on.
            model.ReadGameMemory = false;
            await Shot("readingoff", 900);
            model.ReadGameMemory = true;
            model.SetCollection(saved.Collection);
            var cards = host.Cards;
            model.SetCards(CardDb.Empty);
            await Shot("nocards", 900);
            model.SetCards(cards);
        }
        else
        {
            Console.WriteLine("collectionpage: the card data lacks the cards for the made-up states, skipped");
        }

        main.Width = width;
        main.Height = height;
        model.SetCollection(host.Session.Collection);
        model.SetCosmetics(host.Session.Cosmetics);
        model.ShowCollectionTab("Cards");
    }
}
