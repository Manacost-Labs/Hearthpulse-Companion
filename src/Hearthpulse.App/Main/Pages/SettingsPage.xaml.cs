using System.Windows;
using System.Windows.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.SettingsTabs;

namespace Hearthpulse.App.Main.Pages;

/// <summary>
/// The Settings page's content, built on the first visit (MainWindow.SettingsView) instead of with the window; each tab
/// is built when first asked for (shown, searched, or by the window in the background once the page is drawn). What its
/// tabs and switches do stays with the window (MainWindow.Settings.cs, MainWindow.SettingsTools.cs).
/// </summary>
public partial class SettingsPage : UserControl
{
    /// <summary>The tabs' names, in the order of their buttons.</summary>
    private static readonly string[] TabNames =
        ["SettingsGeneral", "SettingsAppearance", "SettingsOverlay", "SettingsTracker", "SettingsStream", "SettingsAccount", "SettingsData", "SettingsAbout"];

    /// <summary>Under this width the sections' list leaves its column and becomes tiles over the open section.</summary>
    private const double NarrowBelow = 800;

    /// <summary>Narrower than this (the smallest window at 120 %) four tiles in a row would cut "Appearance" and "About".</summary>
    private const double SmallBelow = 620;

    private readonly UserControl?[] _tabs = new UserControl?[TabNames.Length];

    private int _columns;

    public SettingsPage() => InitializeComponent();

    /// <summary>A tab button was checked.</summary>
    public event Action? TabChanged;

    /// <summary>A tab was built (hidden): the window wires it.</summary>
    public event Action<UserControl>? TabBuilt;

    /// <summary>The tab buttons, General first.</summary>
    internal RadioButton[] TabButtons =>
        [SettingsTabGeneral, SettingsTabAppearance, SettingsTabOverlay, SettingsTabTracker, SettingsTabStream, SettingsTabAccount, SettingsTabData, SettingsTabAbout];

    internal GeneralSettings SettingsGeneral => Tab<GeneralSettings>(0);

    internal AppearanceSettings SettingsAppearance => Tab<AppearanceSettings>(1);

    internal OverlaySettings SettingsOverlay => Tab<OverlaySettings>(2);

    internal TrackerSettings SettingsTracker => Tab<TrackerSettings>(3);

    internal StreamSettings SettingsStream => Tab<StreamSettings>(4);

    internal AccountSettings SettingsAccount => Tab<AccountSettings>(5);

    internal DataSettings SettingsData => Tab<DataSettings>(6);

    internal AboutSettings SettingsAbout => Tab<AboutSettings>(7);

    /// <summary>The tab of the button at <paramref name="index"/>, built if it was not.</summary>
    internal UserControl TabAt(int index) => index switch
    {
        0 => SettingsGeneral,
        1 => SettingsAppearance,
        2 => SettingsOverlay,
        3 => SettingsTracker,
        4 => SettingsStream,
        5 => SettingsAccount,
        6 => SettingsData,
        _ => SettingsAbout,
    };

    /// <summary>The tab at <paramref name="index"/> if it is built, else null (nothing is built).</summary>
    internal UserControl? BuiltTab(int index) => _tabs[index];

    /// <summary>The Overlay tab if it is built.</summary>
    internal OverlaySettings? BuiltOverlay => _tabs[2] as OverlaySettings;

    /// <summary>Builds the first tab not built yet; false when every tab is.</summary>
    internal bool BuildNextTab()
    {
        var next = Array.IndexOf(_tabs, null);
        if (next < 0)
        {
            return false;
        }

        _ = TabAt(next);
        return true;
    }

    /// <summary>A tab built hidden among the others in the list's order, revealing itself when shown.</summary>
    private T Tab<T>(int index) where T : UserControl, new()
    {
        if (_tabs[index] is T built)
        {
            return built;
        }

        var tab = new T { Name = TabNames[index], Visibility = Visibility.Collapsed };
        Motion.SetRevealOnShow(tab, true);
        SettingsTabsArea.Children.Insert(_tabs.Take(index).Count(t => t is not null), tab);
        _tabs[index] = tab;
        TabBuilt?.Invoke(tab);
        return tab;
    }

    private void OnTab(object sender, RoutedEventArgs e)
    {
        // A tab is not a setting: stop Checked here so the window's OnSettingChanged does not re-apply every setting. The
        // tab is saved with the next change or on exit.
        e.Handled = true;
        TabChanged?.Invoke();
    }

    /// <summary>A section picked in the list while a query is typed: the query goes, so the section shows.</summary>
    private void OnNavClick(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel { SettingsSearching: true } model)
        {
            model.SettingsQuery = string.Empty;
        }
    }

    private void OnLayoutSize(object sender, SizeChangedEventArgs e) => Arrange(e.NewSize.Width >= NarrowBelow ? 1 : e.NewSize.Width >= SmallBelow ? 4 : 3);

    /// <summary>
    /// Narrow: the section moves to the row under the tiles, so their cell is only as tall as they are and StickyHeader
    /// leaves them in place.
    /// </summary>
    private void Arrange(int columns)
    {
        if (_columns == columns)
        {
            return;
        }

        _columns = columns;
        var narrow = columns > 1;
        NavColumn.Width = narrow ? new GridLength(1, GridUnitType.Star) : new GridLength(208);
        NavColumn.MaxWidth = narrow ? 780 : double.PositiveInfinity;
        GapColumn.Width = new GridLength(narrow ? 0 : 24);
        ContentColumn.Width = narrow ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        Grid.SetRow(SettingsContent, narrow ? 1 : 0);
        Grid.SetColumn(SettingsContent, narrow ? 0 : 2);
        SettingsContent.Margin = new Thickness(0, narrow ? 16 : 0, 0, 0);
        SettingsNavList.Columns = columns;
        SettingsNav.SetCompact(SettingsNavList, narrow);
    }
}
