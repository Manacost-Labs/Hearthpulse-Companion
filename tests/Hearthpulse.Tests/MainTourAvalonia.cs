using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Hosting;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Progression;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Migration;

namespace Hearthpulse.Tests;

/// <summary>
/// The Avalonia main window with a season of games, a collection and achievements in it, and a way through all its pages
/// but Home. Runs on the headless platform of the suite that calls it: this one's (no real text) or the Windows suite's
/// (Skia, the app's fonts), which links this file.
/// </summary>
internal static class MainTourAvalonia
{
    public static void WithMain(string language, Size size, double scale, Action<Window, MainView, MainViewModel> check)
    {
        Loc.Instance.SetLanguage(language);
        var history = TestHistory.At(Path.Combine(AppPaths.Root, Guid.NewGuid().ToString("N") + ".db"));
        foreach (var game in VisualBaseline.Games)
        {
            history.Add(game);
        }

        ArenaRunsScene.AddTo(history);
        var settings = new AppSettings { InterfaceScale = scale };
        var model = new MainViewModel(history, settings, TestDataFolder.App)
        {
            Background = BackgroundWork.Inline, SaveSettings = _ => { }, AchievementsReadable = true, CollectionReadable = true,
            // Never looks for the trackers installed on this PC: their games are the player's own.
            Migration = new MigrationViewModel(() => CollectionPageFixture.Cards, history, settings, () => Task.CompletedTask, _ => []),
        };
        model.SetCards(CollectionPageFixture.Cards);
        var view = new MainView { DataContext = model };
        var window = new Window { Width = size.Width, Height = size.Height };
        if (!Application.Current!.TryGetResource("UiFont", null, out _))
        {
            window.Resources["UiFont"] = FontFamily.Default;
        }

        window.Content = view;
        // Without motion one page is on screen at a time: nothing of the one before fades out under it.
        Motion.Reduced = true;
        window.Show();
        try
        {
            Wait(window, model.RefreshAsync());
            model.SetAchievements(AchievementsScene.Build(DateTime.UtcNow, confirmed: true));
            model.SetCollection(CollectionPageFixture.Collection());
            model.SetCosmetics(CollectionPageFixture.Cosmetics());
            check(window, view, model);
        }
        finally
        {
            window.Close();
            Motion.Reduced = false;
            Loc.Instance.SetLanguage(Loc.English);
        }
    }

    /// <summary>Every page but Home, every tab of Collection and Settings, a deck's page and a match page of each kind.</summary>
    public static void Visit(Window window, MainView view, MainViewModel model, Action<string> at)
    {
        foreach (var page in MainViewModel.NavPages.Except(["Overview", "Settings", "Collection"], StringComparer.Ordinal))
        {
            view.ShowPage(page);
            at(page);
        }

        view.ShowPage("Collection");
        foreach (var tab in new[] { "Cards", "Sets", "Skins", "Coins", "Backs" })
        {
            model.ShowCollectionTab(tab);
            at("Collection " + tab);
        }

        view.ShowPage("Settings");
        foreach (var tab in new[] { "General", "Appearance", "Overlay", "Tracker", "Stream", "Account", "Data", "About" })
        {
            view.ShowSettingsTab(tab);
            at("Settings " + tab);
        }

        view.ShowPage("Standard");
        Settle(window);
        model.OpenDeckPage(model.DeckFamiliesShown[0].Key);
        at("Deck");
        model.GoBack("Standard");
        foreach (var key in new[] { "baseline-bg", "baseline-standard" })
        {
            Wait(window, model.OpenMatchPageAsync(key));
            at("Match " + key);
        }
    }

    public static void Wait(Window window, Task task)
    {
        while (!task.IsCompleted)
        {
            Settle(window);
        }

        task.GetAwaiter().GetResult();
    }

    public static void Settle(Window window)
    {
        for (var pass = 0; pass < 50; pass++)
        {
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
        }

        window.UpdateLayout();
    }
}
