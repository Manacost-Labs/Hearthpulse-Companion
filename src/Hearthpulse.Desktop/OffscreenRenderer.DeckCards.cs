using Avalonia.Controls;
using Avalonia.VisualTree;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Decks;

namespace Hearthpulse.Desktop;

/// <summary>
/// Render-check scenes of the deck page's card performance tab: on the deck of the data copy as it is, and on the made-up
/// deck of <see cref="DeckCardsScene"/> with its 80 games; and of its collection block by a saved collection.
/// </summary>
internal static partial class OffscreenRenderer
{
    /// <summary>
    /// The tab on the open deck (<c>main-deck-cards</c>: the tables card, <c>-full</c>: the whole page), then on the made-up
    /// deck (<c>main-deck-cards-sample</c>, <c>-sample-full</c>, and at phone width <c>-sample-compact</c>), at
    /// <c>HEARTHPULSE_RENDER_WIDTH</c> when set, the tab's two empty states (<c>-few</c>, <c>-nodata</c>), then the collection
    /// block on the made-up deck of <see cref="CollectionScene"/> by a saved collection (<c>main-deck-collection-saved</c>).
    /// The data copy's deck, its mulligan tab and the window's size are put back.
    /// </summary>
    private static async Task RenderDeckCardsAsync(Window main, MainView view, AppHost host, string folder)
    {
        var (width, height) = (main.Width, main.Height);
        var key = host.Main.DeckPage.Key;
        if (RenderWidth is { } wanted)
        {
            main.Width = wanted;
        }

        try
        {
            await SaveCardsTabAsync(main, view, folder, "main-deck-cards");
            if (DeckCardsScene.Build(host.Cards) is not { } sample)
            {
                Console.WriteLine("deck cards: the card data lacks the cards for the scene, skipped");
                return;
            }

            host.Main.OpenSampleDeck(sample);
            await SaveCardsTabAsync(main, view, folder, "main-deck-cards-sample");

            // Phone width: the cells of a row stack under the card.
            main.Width = 420;
            main.Height = 7000;
            await Settle();
            if (TablesCard(view) is { } tables)
            {
                SaveCrop(main, tables, Path.Combine(folder, "main-deck-cards-sample-compact.png"));
            }

            main.Width = RenderWidth ?? width;
            main.Height = 3600;
            await SaveEmptyStatesAsync(main, view, host, folder);
            await SaveCollectionBlockAsync(main, view, host, folder);
        }
        finally
        {
            main.Width = width;
            main.Height = height;
            if (view.GetVisualDescendants().OfType<RadioButton>().FirstOrDefault(r => r.Name == "TabDeckMulligan") is { } mulligan)
            {
                mulligan.IsChecked = true;
            }

            if (key is not null)
            {
                host.Main.OpenDeckPage(key);
                await Settle();
            }
        }
    }

    /// <summary>
    /// The collection block of the deck page by a saved collection, the player's own case (a dimmed label that says so), on
    /// the made-up deck and collection of <see cref="CollectionScene"/>; the session's own collection comes back after.
    /// </summary>
    private static async Task SaveCollectionBlockAsync(Window main, MainView view, AppHost host, string folder)
    {
        if (CollectionScene.Build(host.Cards, confirmed: false) is not { } scene)
        {
            Console.WriteLine("deck collection: the card data lacks the cards for the scene, skipped");
            return;
        }

        host.Main.SetCollection(scene.Collection);
        host.Main.OpenSampleDeck(scene.Deck);
        await Settle();
        var block = view.GetVisualDescendants().OfType<DeckDetailsView>().FirstOrDefault()?.GetVisualDescendants().OfType<StackPanel>()
            .FirstOrDefault(p => p.Name == "DeckCollection");
        if (block is { IsEffectivelyVisible: true })
        {
            SaveCrop(main, block, Path.Combine(folder, "main-deck-collection-saved.png"));
        }
        else
        {
            Console.WriteLine("deck collection: the page shows no collection block");
        }

        host.Main.SetCollection(host.Session.Collection);
    }

    /// <summary>The tab's empty states on made-up games: four that saved their cards, twelve that saved none.</summary>
    private static async Task SaveEmptyStatesAsync(Window main, MainView view, AppHost host, string folder)
    {
        foreach (var (name, family) in new[]
        {
            ("main-deck-cards-few", DeckCardsScene.Build(host.Cards, 4)),
            ("main-deck-cards-nodata", DeckCardsScene.Build(host.Cards, 12, cardData: false)),
        })
        {
            if (family is not null)
            {
                host.Main.OpenSampleDeck(family);
                await SaveCardsTabAsync(main, view, folder, name, full: false);
            }
        }
    }

    /// <summary>Shows the card performance tab of the open deck page in a tall window and saves the tables card and, with <paramref name="full"/>, the window.</summary>
    private static async Task SaveCardsTabAsync(Window main, MainView view, string folder, string name, bool full = true)
    {
        if (view.GetVisualDescendants().OfType<RadioButton>().FirstOrDefault(r => r.Name == "TabDeckCards") is { } tab)
        {
            tab.IsChecked = true;
        }

        main.Height = 3600;
        await Settle();
        if (TablesCard(view) is { } tables)
        {
            SaveCrop(main, tables, Path.Combine(folder, name + ".png"));
        }

        if (full)
        {
            await Save(main, Path.Combine(folder, name + "-full.png"));
        }
    }

    private static StackPanel? TablesCard(MainView view) =>
        view.GetVisualDescendants().OfType<DeckDetailsView>().FirstOrDefault()?.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(b => b.Name == "DeckTables");
}
