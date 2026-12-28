using Avalonia.Controls;
using Avalonia.Threading;
using Hearthpulse.Core.Stats;
using Hearthpulse.UI.Main.Pages;

namespace Hearthpulse.UI.Main;

/// <summary>Creates, attaches and switches dashboard pages as the player visits them.</summary>
public partial class MainView
{
    // Only the pages built so far take part in navigation, settings traversal and transitions.
    private List<Control> Pages => field ??=
    [
        PageOverview, PageDeck, PageCard, PageMatch, PageSettings,
    ];

    internal BattlegroundsPage PageBattlegrounds => field ??= AddPage(new BattlegroundsPage { Name = nameof(PageBattlegrounds) });
    internal ConstructedPageView PageConstructed => field ??= AddPage(new ConstructedPageView { Name = nameof(PageConstructed) });
    private ArenaPageView PageArena => field ??= AddPage(new ArenaPageView { Name = nameof(PageArena) });
    internal BrawlPageView PageBrawl => field ??= AddPage(new BrawlPageView { Name = nameof(PageBrawl) });

    private HistoryPage PageHistory => field ??= AddPage(new HistoryPage { Name = nameof(PageHistory) });
    private CollectionPage PageCollection => field ??= AddPage(new CollectionPage { Name = nameof(PageCollection) });
    private AchievementsPage PageAchievements => field ??= AddPage(new AchievementsPage { Name = nameof(PageAchievements) });
    private WrappedPage PageWrapped => field ??= AddPage(new WrappedPage { Name = nameof(PageWrapped) });

    // These pages include the charts and tables. Build each once, just before its first Attach.
    private T AddPage<T>(T page) where T : UserControl
    {
        if (page is BattlegroundsPage battlegrounds)
        {
            battlegrounds.Replay3DSetupRequested += ShowReplay3DSetup;
        }

        if (page is HistoryPage)
        {
            Grid.SetRow(page, 1);
        }
        else
        {
            Grid.SetRowSpan(page, 2);
        }

        page.IsVisible = false;
        Pages.Add(page);
        return page;
    }

    /// <summary>
    /// Before binding the desktop window, defer styling hidden pages until their first visit. Settings reads
    /// <see cref="AppSettings"/> when it joins (<see cref="Attach"/>), so a switch changed elsewhere before that shows right.
    /// </summary>
    public void DeferHiddenPages()
    {
        foreach (var page in Pages)
        {
            if (!page.IsVisible)
            {
                ContentArea.Children.Remove(page);
            }
        }
    }

    /// <summary>
    /// A deferred page joins the view on its first visit. Its two-way switches and sliders take their values from the
    /// settings then: that is not the player changing them, so nothing is saved or applied.
    /// </summary>
    private void Attach(Control page)
    {
        _syncingSettings = true;
        try
        {
            // Let styles supply the stage portrait's placeholder before CardArt sees the inherited game.
            // These page roots inherit their model from the view, including after a later model swap.
            page.DataContext = null;
            ContentArea.Children.Add(page);
            page.ClearValue(DataContextProperty);
        }
        finally
        {
            _syncingSettings = false;
        }

        UpdateTilePanels();
    }

    /// <summary>Tells the view model the page <paramref name="shown"/> (null: no page change) and shows the checked pages.</summary>
    private void UpdatePages(string? shown)
    {
        _viewModel?.PageShown(shown);

        // The old page fades out under the new one, which comes in once it has been laid out, as in the WPF app
        // (PageSwitch; instant with motion off).
        var page = PageToShow();
        BuildDetails(page);
        if (page.Parent is null)
        {
            Attach(page);
        }

        _pages.Show(page, Pages);

        // Panels of a page that was hidden are created on its first layout.
        Dispatcher.UIThread.Post(UpdateTilePanels, DispatcherPriority.Loaded);
    }

    /// <summary>
    /// The page the sidebar item checked last and the open deck, card or match call for. By <see cref="_page"/>, not the
    /// buttons: Avalonia checks the new button while the old one is still checked.
    /// </summary>
    private Control PageToShow()
    {
        var constructed = _page is ConstructedPage.Standard or ConstructedPage.Wild;
        return _page switch
        {
            "Battlegrounds" => PageBattlegrounds,
            // The card page stands over the Standard or Wild page and the deck page: Back returns to the page it was
            // opened from. The deck page stands in for the Standard or Wild page while a deck is open (the nav stays).
            _ when constructed && _viewModel?.CardOpen == true => PageCard,
            _ when constructed && _viewModel?.DeckOpen == true => PageDeck,
            _ when constructed => PageConstructed,
            "Arena" => PageArena,
            "Brawl" => PageBrawl,
            // The match page stands in for the History list while a game is open.
            "History" => _viewModel?.MatchOpen == true ? PageMatch : PageHistory,
            "Collection" => PageCollection,
            "Achievements" => PageAchievements,
            "Wrapped" => PageWrapped,
            "Settings" => PageSettings,
            _ => PageOverview,
        };
    }
}
