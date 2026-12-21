using Hearthpulse.Core;
using Hearthpulse.Core.Api;

namespace Hearthpulse.UI;

/// <summary>Loads this week's Tavern Brawl overview, decks, and class win rates for the Brawl page (docs/brawl.md).</summary>
public sealed partial class AppHost
{
    /// <summary>Loaded with the community stats (start-up and every refresh); the API answers are cached like the other sets.</summary>
    public async Task LoadBrawlMetaAsync()
    {
        var data = new HearthpulseData(Api);
        try
        {
            var meta = await data.LoadBrawlMetaAsync();
            Diag.Info($"Brawl meta: {meta.Classes.Count} classes, {meta.TotalGames} games");
            Main.SetBrawlMeta(meta);
        }
        catch (Exception ex)
        {
            Diag.Error("Brawl stats unavailable", ex);
            Main.BrawlMetaUnavailable();
        }

        Main.SetBrawlDecks(await data.LoadBrawlDecksAsync());
        // The week's article of hs-manacost.ru (the owner's site): never throws, nothing current hides the card.
        Main.SetBrawlArticles(await new ManacostArticles(Http).LoadAsync());
    }
}
