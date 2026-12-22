using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Data;
using Hearthpulse.Core.Replay;
using Hearthpulse.UI.Infrastructure;
using Hearthpulse.UI.Main;
using Hearthpulse.UI.Main.Home;
using Hearthpulse.UI.Main.Match;
using Hearthpulse.UI.Main.Pages;

namespace Hearthpulse.Tests;

/// <summary>
/// The Avalonia History list reaches the page's bottom and scrolls to the very last game, with Battlegrounds rows between
/// Constructed ones. Owner's report "в истории баг что список не до конца", 2026-12-07; the WPF twin is
/// <c>HistoryListLayoutTests</c> in the Windows suite.
/// </summary>
public sealed class HistoryListLayoutTests
{
    private static List<LibraryCard> Games(int count) => [.. Enumerable.Range(0, count).Select(Game)];

    private static LibraryCard Game(int i)
    {
        if (i % 3 == 0)
        {
            var bg = new LibraryCard(ReplayShelf.Recent, $"g{i}.hpr", $"k{i}", battlegrounds: true)
            {
                Title = "Hero " + i, Caption = "14 ходов, уровень 5, 27 мин", Result = "1", Place = "1", Time = "12:49",
            };
            bg.SetTable(() => new HomeTable([.. Enumerable.Range(1, 7).Select(m => new StripMinion(new MinionFace("BG21_00" + m, 136, 63, false), "Minion " + m))], [], string.Empty, string.Empty));
            return bg;
        }

        return new LibraryCard(ReplayShelf.Recent, null, $"k{i}", battlegrounds: false)
        {
            Title = "Жрец " + i, Caption = "Рейтинговая, Вольный, vs Разбойник, 7 ходов, 8 мин, Золото 9", Opponent = "vs Разбойник", Result = "Победа", Time = "10:35",
        };
    }

    [Theory]
    [InlineData(1040, 660)]
    [InlineData(1260, 840)]
    [InlineData(420, 700)]
    public void The_list_fills_the_page_and_scrolls_to_the_last_game(double width, double height) => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        var model = new MainViewModel(HistoryStore.InMemory(), new AppSettings { SetupDone = true }, TestDataFolder.App)
        {
            Background = BackgroundWork.Inline,
            SaveSettings = _ => { },
        };
        var view = new MainView { DataContext = model };
        var window = new Window { Width = width, Height = height, Content = view };
        window.Resources["UiFont"] = FontFamily.Default;
        try
        {
            window.Show();
            view.ShowPage("History");
            var games = Games(103);
            model.Library.SetCards(games);
            PageRowsPanelAvaloniaTests.Settle(window);

            var page = view.GetVisualDescendants().OfType<HistoryPage>().Single();
            var list = page.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "List");
            var bottom = list.TranslatePoint(new Point(0, list.Bounds.Height), page)!.Value.Y;
            Assert.Equal(page.Bounds.Height, bottom, 0.5);

            // The list's own viewport is bounded by the page: it scrolls, the page does not.
            var scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();
            Assert.True(scroller.Viewport.Height < scroller.Extent.Height, $"viewport {scroller.Viewport.Height}, extent {scroller.Extent.Height}");
            Assert.True(scroller.Viewport.Height <= list.Bounds.Height + 0.5, $"viewport {scroller.Viewport.Height}, list {list.Bounds.Height}");

            // One scroll reaches the end: a row is measured at its final height when it is built.
            scroller.ScrollToEnd();
            PageRowsPanelAvaloniaTests.Settle(window);
            Assert.InRange(scroller.Offset.Y, scroller.Extent.Height - scroller.Viewport.Height - 0.5, scroller.Extent.Height);

            var last = Assert.IsAssignableFrom<Control>(list.ContainerFromIndex(games.Count - 1));
            Assert.True(last.IsEffectivelyVisible);
            var top = last.TranslatePoint(default, scroller)!.Value.Y;
            var end = last.TranslatePoint(new Point(0, last.Bounds.Height), scroller)!.Value.Y;
            // Scrolled to the end, the last game ends at the viewport's bottom; whole when it fits.
            var whole = last.Bounds.Height <= scroller.Viewport.Height;
            Assert.True(Math.Abs(end - scroller.Viewport.Height) <= 1 && (!whole || top >= -0.5), $"the last game spans {top}..{end}, the viewport is {scroller.Viewport.Height}");
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
        }
    });
}
