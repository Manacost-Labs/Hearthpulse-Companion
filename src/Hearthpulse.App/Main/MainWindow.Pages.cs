using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using St = Hearthpulse.App.Main.SettingsTabs;

namespace Hearthpulse.App.Main;

/// <summary>The pages built on first use (Battlegrounds, Standard/Wild, Arena, Tavern Brawl, History, the library pages, a deck, a card, a match) and the tabs inside them.</summary>
public partial class MainWindow
{
    private Pages.BattlegroundsPage? _battlegrounds;
    private Pages.ConstructedPageView? _constructed;
    private Pages.ArenaPageView? _arena;
    private Pages.BrawlPageView? _brawl;
    private Pages.HistoryPage? _history;
    private Pages.CollectionPage? _collectionPage;
    private Pages.AchievementsPage? _achievementsPage;
    private Pages.WrappedPage? _wrappedPage;

    /// <summary>The Battlegrounds page, built on first use (a visit, a tab, a render) rather than with the window.</summary>
    public Pages.BattlegroundsPage PageBattlegrounds => _battlegrounds ??= BuildBattlegrounds();

    private Pages.BattlegroundsPage BuildBattlegrounds()
    {
        var page = Build(SlotBattlegrounds, new Pages.BattlegroundsPage { Name = nameof(PageBattlegrounds) });
        page.Replay3DSetupRequested += ShowReplay3DSetup;
        return page;
    }

    /// <summary>The Standard/Wild page, built on first use.</summary>
    public Pages.ConstructedPageView PageConstructed => _constructed ??= Build(SlotConstructed, new Pages.ConstructedPageView { Name = nameof(PageConstructed) });

    /// <summary>The Arena page, built on first use.</summary>
    public Pages.ArenaPageView PageArena => _arena ??= Build(SlotArena, new Pages.ArenaPageView { Name = nameof(PageArena) });

    /// <summary>The Tavern Brawl page, built on first use.</summary>
    public Pages.BrawlPageView PageBrawl => _brawl ??= Build(SlotBrawl, new Pages.BrawlPageView { Name = nameof(PageBrawl) });

    /// <summary>The History page, built on first use.</summary>
    public Pages.HistoryPage PageHistory => _history ??= Build(SlotHistory, new Pages.HistoryPage { Name = nameof(PageHistory) });

    /// <summary>The Collection page, built on first use.</summary>
    public Pages.CollectionPage PageCollection => _collectionPage ??= Build(SlotCollection, new Pages.CollectionPage { Name = nameof(PageCollection) });

    /// <summary>The Achievements page, built on first use.</summary>
    public Pages.AchievementsPage PageAchievements => _achievementsPage ??= Build(SlotAchievements, new Pages.AchievementsPage { Name = nameof(PageAchievements) });

    /// <summary>The Recap page, built on first use.</summary>
    public Pages.WrappedPage PageWrapped => _wrappedPage ??= Build(SlotWrapped, new Pages.WrappedPage { Name = nameof(PageWrapped) });

    /// <summary>Puts a page built late into its slot, hidden until the navigation shows it.</summary>
    private static T Build<T>(ContentControl slot, T page) where T : FrameworkElement
    {
        page.Visibility = Visibility.Collapsed;
        slot.Content = page;
        return page;
    }

    private Pages.SettingsPage? _settingsView;
    private Setup.SetupWizard? _setup;

    /// <summary>
    /// The Settings page's content (tab bar and search), built on the first visit, a tab asked for, or a render, rather
    /// than with the window (TASK-2026-11-23-perf-arch-round2, AC3). It opens on the tab shown last, built at once; the
    /// other tabs follow one by one at background priority once it is drawn (input goes between them), so that switching
    /// tabs or searching finds them built.
    /// </summary>
    internal Pages.SettingsPage SettingsView => _settingsView ?? BuildSettings();

    /// <summary>The Settings page's frame, its content built.</summary>
    private ScrollViewer SettingsFrame
    {
        get
        {
            _ = SettingsView;
            return PageSettings;
        }
    }

    internal St.GeneralSettings SettingsGeneral => SettingsView.SettingsGeneral;

    internal St.AppearanceSettings SettingsAppearance => SettingsView.SettingsAppearance;

    internal St.OverlaySettings SettingsOverlay => SettingsView.SettingsOverlay;

    internal St.TrackerSettings SettingsTracker => SettingsView.SettingsTracker;

    internal St.StreamSettings SettingsStream => SettingsView.SettingsStream;

    internal St.AccountSettings SettingsAccount => SettingsView.SettingsAccount;

    internal St.DataSettings SettingsData => SettingsView.SettingsData;

    internal St.AboutSettings SettingsAbout => SettingsView.SettingsAbout;

    internal St.SettingsSearchBox SettingsSearchBar => SettingsView.SettingsSearchBar;

    private readonly DispatcherTimer _nextSettingsTab = new(DispatcherPriority.Background);

    internal bool BuildingSettingsTabs => _nextSettingsTab.IsEnabled;

    private Pages.SettingsPage BuildSettings()
    {
        var page = new Pages.SettingsPage { Name = nameof(SettingsView) };
        _settingsView = page;
        PageSettings.Content = page;
        // Its names stay reachable through the window, as when the page was part of its XAML (FindName, renders, tools);
        // a tab's when it is built (OnSettingsTabBuilt).
        foreach (var element in page.TabButtons.Concat<FrameworkElement>([page.SettingsSearchBar, page.SettingsTabsArea]))
        {
            RegisterName(element.Name, element);
        }

        // A switch changed by the player saves and applies the settings; the tab buttons stop their own Checked.
        page.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler(OnSettingChanged));
        page.AddHandler(ToggleButton.UncheckedEvent, new RoutedEventHandler(OnSettingChanged));
        page.TabChanged += UpdateSettingsTab;
        page.TabBuilt += OnSettingsTabBuilt;
        ShowSettingsTab(_viewModel.Settings.SettingsTab);
        // A hidden tab can stall several frames of this transition or the next page.
        PageSettings.IsVisibleChanged += OnSettingsVisibilityChanged;
        _nextSettingsTab.Tick += (_, _) =>
        {
            if (IsVisible && !PageSettings.IsVisible)
            {
                _nextSettingsTab.Stop();
                return;
            }

            if (PageSettings.Opacity < 1 || PageSettings.IsVisible && _pages.Current != PageSettings)
            {
                return;
            }

            if (!page.BuildNextTab())
            {
                _nextSettingsTab.Stop();
                PageSettings.IsVisibleChanged -= OnSettingsVisibilityChanged;
            }
        };
        // Off-screen renders can drain the queue immediately.
        if (!IsVisible)
        {
            _nextSettingsTab.Start();
        }

        return page;

        void OnSettingsVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            _nextSettingsTab.Interval = TimeSpan.FromMilliseconds(50);
            _nextSettingsTab.IsEnabled = PageSettings.IsVisible;
        }
    }

    /// <summary>A Settings tab was built: what its buttons, sliders and links do here, and its name in the window.</summary>
    private void OnSettingsTabBuilt(UserControl tab)
    {
        RegisterName(tab.Name, tab);
        switch (tab)
        {
            case St.GeneralSettings general:
                general.SettingClicked += e => OnSettingChanged(general, e);
                break;
            case St.AppearanceSettings appearance:
                appearance.SliderChanged += e => OnSliderChanged(appearance, e);
                break;
            case St.OverlaySettings overlay:
                overlay.SliderChanged += e => OnSliderChanged(overlay, e);
                overlay.DensityChanged += () =>
                {
                    if (IsLoaded)
                    {
                        SettingsChanged?.Invoke();
                    }
                };
                overlay.ArrangeOverlayClicked += e => OnArrangeOverlay(overlay, e);
                break;
            case St.TrackerSettings tracker:
                // Its "overlay is off" banner follows the Overlay tab's switch (two tabs, one binding): that tab is built too.
                BindingOperations.SetBinding(tracker, St.TrackerSettings.OverlayOnProperty,
                    new Binding(nameof(ToggleButton.IsChecked)) { Source = SettingsView.SettingsOverlay.OverlaySetting });
                break;
            case St.DataSettings data:
                data.ReimportClicked += e => OnReimport(data, e);
                data.OpenDataClicked += e => OnOpenData(data, e);
                data.ExportSettingsClicked += OnExportSettings;
                data.ImportSettingsClicked += OnImportSettings;
                break;
        }
    }

    /// <summary>The setup wizard over the page, built when it first opens (a new player, or "Run setup again").</summary>
    private Setup.SetupWizard SetupView
    {
        get
        {
            if (_setup is null)
            {
                _setup = new Setup.SetupWizard { Name = "Setup" };
                _setup.ArrangeRequested += () => ArrangeOverlayRequested?.Invoke();
                // In the window first: the binding then finds the view model at once.
                SlotSetup.Content = _setup;
                _setup.SetBinding(VisibilityProperty, new Binding(nameof(MainViewModel.SetupOpen)) { Converter = (IValueConverter)FindResource("Vis") });
            }

            return _setup;
        }
    }

    /// <summary>The deck page view (used by the UI render check).</summary>
    public Decks.DeckDetailsView DeckDetailsPage => _deck ??= Fill(PageDeck, new Decks.DeckDetailsView(), nameof(MainViewModel.DeckPage));

    private Decks.DeckDetailsView? _deck;

    /// <summary>The card page view (used by the UI render check).</summary>
    public Cards.CardPageView CardDetailsPage => _card ??= Fill(PageCard, new Cards.CardPageView(), nameof(MainViewModel.CardPage));

    private Cards.CardPageView? _card;

    /// <summary>The replay controls and their model are needed only when a game is opened.</summary>
    internal Match.MatchView MatchDetails => field ??= Fill(PageMatch, new Match.MatchView { Name = nameof(MatchDetails) }, nameof(MainViewModel.MatchPage));

    /// <summary>True while the card page closes: the page under it keeps its scroll position.</summary>
    private bool _cardClosing;

    /// <summary>A page view built late, bound to its view model and placed in its scrolling page.</summary>
    private static T Fill<T>(ScrollViewer page, T view, string path) where T : FrameworkElement
    {
        view.SetBinding(DataContextProperty, new Binding(path));
        page.Content = view;
        return view;
    }
}
