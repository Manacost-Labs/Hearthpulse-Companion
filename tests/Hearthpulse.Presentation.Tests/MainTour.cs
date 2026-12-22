using System.Windows;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main;
using Hearthpulse.App.Main.Migration;
using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Progression;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The WPF main window with a season of games, a collection and achievements in it, and a way through all its pages.
/// The Avalonia twin is <see cref="MainTourAvalonia"/>.
/// </summary>
internal static class MainTour
{
    /// <param name="home">A scene of <see cref="HomeScenes"/> in place of the season.</param>
    public static void WithMain(string language, Size size, double scale, Action<MainWindow, MainViewModel> check, string? home = null) => WpfThread.RunFresh(() =>
    {
        Loc.Instance.SetLanguage(language);
        var history = TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));
        foreach (var game in home is null ? VisualBaseline.Games : HomeScenes.Games(home))
        {
            history.Add(game);
        }

        if (home is null)
        {
            ArenaRunsScene.AddTo(history);
        }

        var settings = new AppSettings { InterfaceScale = scale, HistoryImported = home is not null, SetupDone = home is not null };
        var model = new MainViewModel(history, settings, TestApp.Data)
        {
            Background = BackgroundWork.Inline, SaveSettings = _ => { }, AchievementsReadable = true, CollectionReadable = true, ReviewYear = 2026,
            // Never looks for the trackers installed on this PC: their games are the player's own.
            Migration = new MigrationViewModel(() => CollectionPageFixture.Cards, history, settings, () => Task.CompletedTask, _ => home is null ? [] : HomeScenes.OtherTrackers),
        };
        model.SetCards(CollectionPageFixture.Cards);
        Wait(model.RefreshAsync());
        model.SetAchievements(AchievementsScene.Build(DateTime.UtcNow, confirmed: true));
        model.SetCollection(CollectionPageFixture.Collection());
        model.SetCosmetics(CollectionPageFixture.Cosmetics());
        if (home is not null)
        {
            model.Apply(HomeScenes.Live);
            Wait(model.Migration.WorkTask);
        }

        // Without motion one page is on screen at a time: nothing of the one before fades out under it.
        Motion.Reduced = true;
        var window = new MainWindow(model)
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, Width = size.Width, Height = size.Height, ShowActivated = false, ShowInTaskbar = false,
        };
        window.Show();
        Pump();
        try
        {
            check(window, model);
        }
        finally
        {
            Motion.Reduced = false;
            Loc.Instance.SetLanguage(Loc.English);
            window.CloseForReal();
            Pump();
        }
    });

    /// <summary>Every page, every tab of Collection and Settings, a deck's page and a match page of each kind.</summary>
    public static void Visit(MainWindow window, MainViewModel model, Action<string> at)
    {
        foreach (var page in MainViewModel.NavPages.Except(["Settings", "Collection"], StringComparer.Ordinal))
        {
            window.ShowPage(page);
            at(page);
        }

        window.ShowPage("Collection");
        foreach (var tab in new[] { "Cards", "Sets", "Skins", "Coins", "Backs" })
        {
            model.ShowCollectionTab(tab);
            at("Collection " + tab);
        }

        window.ShowPage("Settings");
        foreach (var tab in new[] { "General", "Appearance", "Overlay", "Tracker", "Stream", "Account", "Data", "About" })
        {
            window.ShowSettingsTab(tab);
            at("Settings " + tab);
        }

        window.ShowPage("Standard");
        Pump();
        model.OpenDeckPage(model.DeckFamiliesShown[0].Key);
        at("Deck");
        model.GoBack("Standard");
        foreach (var key in new[] { "baseline-bg", "baseline-standard" })
        {
            Wait(model.OpenMatchPageAsync(key));
            at("Match " + key);
        }
    }

    public static void Wait(Task task)
    {
        while (!task.IsCompleted)
        {
            Pump();
        }

        task.GetAwaiter().GetResult();
    }

    public static void Pump()
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
