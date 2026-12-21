using System.IO;
using System.Windows;
using System.Windows.Controls;
using Hearthpulse.Core.Constructed;
using Hearthpulse.Core.Stats;

namespace Hearthpulse.App;

/// <summary>
/// Render-check scenes of the deck page's card performance tab: on the deck of the data copy as it is, and on the made-up
/// deck of <see cref="DeckCardsScene"/> with its 80 games; and of its collection block by a saved collection.
/// </summary>
public partial class App
{
    /// <summary>
    /// The tab on the open deck (<c>main-deck-cards</c>: the tables card, <c>-full</c>: the whole page), then on the made-up
    /// deck (<c>main-deck-cards-sample</c>, <c>-sample-full</c>), its two empty states (<c>-few</c>, <c>-nodata</c>), then the
    /// collection block on the made-up deck of <see cref="CollectionScene"/> by a saved collection
    /// (<c>main-deck-collection-saved</c>). That deck stays open (the caller closes the page); the mulligan tab and the
    /// window's height are put back.
    /// </summary>
    private async Task RenderDeckCardsAsync(string folder)
    {
        var height = _main.Height;
        try
        {
            await SaveCardsTabAsync(folder, "main-deck-cards");
            if (DeckCardsScene.Build(_cards) is not { } sample)
            {
                Console.WriteLine("deck cards: the card data lacks the cards for the scene, skipped");
                return;
            }

            _mainViewModel.OpenSampleDeck(sample);
            await SaveCardsTabAsync(folder, "main-deck-cards-sample");
            await SaveEmptyStatesAsync(folder);
            await SaveCollectionBlockAsync(folder);
        }
        finally
        {
            if (_main.DeckDetailsPage.FindName("TabDeckMulligan") is RadioButton mulligan)
            {
                mulligan.IsChecked = true;
            }

            _main.Height = height;
        }
    }

    /// <summary>
    /// The collection block of the deck page by a saved collection, the player's own case (a dimmed label that says so), on
    /// the made-up deck and collection of <see cref="CollectionScene"/>; the session's own collection comes back after.
    /// </summary>
    private async Task SaveCollectionBlockAsync(string folder)
    {
        if (CollectionScene.Build(_cards, confirmed: false) is not { } scene)
        {
            Console.WriteLine("deck collection: the card data lacks the cards for the scene, skipped");
            return;
        }

        _mainViewModel.SetCollection(scene.Collection);
        _mainViewModel.OpenSampleDeck(scene.Deck);
        await Task.Delay(2500);
        _main.UpdateLayout();
        if (_main.DeckDetailsPage.FindName("DeckCollection") is FrameworkElement { IsVisible: true } block)
        {
            SaveCard(block, Path.Combine(folder, "main-deck-collection-saved.png"));
        }
        else
        {
            Console.WriteLine("deck collection: the page shows no collection block");
        }

        _mainViewModel.SetCollection(_session.Collection);
    }

    /// <summary>The tab's empty states on made-up games: four that saved their cards, twelve that saved none.</summary>
    private async Task SaveEmptyStatesAsync(string folder)
    {
        foreach (var (name, family) in new[]
        {
            ("main-deck-cards-few", DeckCardsScene.Build(_cards, 4)),
            ("main-deck-cards-nodata", DeckCardsScene.Build(_cards, 12, cardData: false)),
        })
        {
            if (family is not null)
            {
                _mainViewModel.OpenSampleDeck(family);
                await SaveCardsTabAsync(folder, name, full: false);
            }
        }
    }

    /// <summary>Shows the card performance tab of the open deck page in a tall window and saves the tables card and, with <paramref name="full"/>, the page.</summary>
    private async Task SaveCardsTabAsync(string folder, string name, bool full = true)
    {
        var page = _main.DeckDetailsPage;
        if (page.FindName("TabDeckCards") is RadioButton tab)
        {
            tab.IsChecked = true;
        }

        _main.Height = 3600;
        await Task.Delay(2500);
        _main.UpdateLayout();
        if (page.FindName("DeckTables") is FrameworkElement tables)
        {
            SaveCard(tables, Path.Combine(folder, name + ".png"));
        }

        if (full && _main.FindName("PageDeck") is ScrollViewer { Content: FrameworkElement content })
        {
            SaveFull(content, Path.Combine(folder, name + "-full.png"));
        }
    }
}
