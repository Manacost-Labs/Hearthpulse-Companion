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
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>
/// The Avalonia row of History by its page's width: the whole table inside it, the time in its column or in the caption,
/// the game's buttons unseen until asked for and then in the time's or the caption's place. The WPF twin is
/// LibraryRowXamlTests.
/// </summary>
public sealed partial class LocBindingTests
{
    [Theory]
    [InlineData(1260)]
    [InlineData(1040)]
    [InlineData(420)]
    public void A_history_row_follows_the_pages_width_and_shows_its_buttons_on_demand(double width) => Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        var model = new MainViewModel(HistoryStore.InMemory(), new AppSettings { SetupDone = true }, TestDataFolder.App) { Background = BackgroundWork.Inline };
        var view = new MainView { DataContext = model };
        var window = new Window { Width = width, Height = 840, Content = view };
        window.Resources["UiFont"] = FontFamily.Default;
        try
        {
            window.Show();
            view.ShowPage("History");
            var card = new LibraryCard(ReplayShelf.Recent, "a.hpr", "key", battlegrounds: true) { Title = "Hero", Caption = "14 ходов, уровень 5, 27 мин", Time = "12:49", Place = "1", ResultKey = "Win" };
            card.SetTable(() => new HomeTable([.. Enumerable.Range(1, 7).Select(i => new StripMinion(new MinionFace("BG21_00" + i, 136, 63, i % 2 == 0), "Minion " + i))], [], string.Empty, string.Empty));
            model.Library.SetCards([card]);
            PageRowsPanelAvaloniaTests.Settle(window);

            var page = view.GetVisualDescendants().OfType<HistoryPage>().Single();
            var row = page.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("libraryCard"));
            var board = row.GetVisualDescendants().OfType<BoardStrip>().Single();
            var right = board.TranslatePoint(new Point(board.Bounds.Width, 0), row)!.Value.X;
            Assert.True(board.Bounds.Width > 200 && right <= row.Bounds.Width - 15.5, $"{width}: the board is {board.Bounds.Width} wide and ends at {right} of {row.Bounds.Width}");
            Assert.Equal(card.TableTitle, Avalonia.Automation.AutomationProperties.GetName(board));

            var narrow = page.Bounds.Width < PageWidth.Narrow;
            Assert.Equal(width < 1260, narrow);
            var facts = row.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("facts") && t.IsEffectivelyVisible);
            Assert.Equal(narrow ? card.CaptionNarrow : card.Caption, facts.Text);
            var time = row.GetVisualDescendants().OfType<StackPanel>().Single(t => t.Classes.Contains("cardTime"));
            Assert.Equal(!narrow, time.IsVisible);

            var actions = row.GetVisualDescendants().OfType<ContentControl>().Single(t => t.Classes.Contains("cardActions"));
            Assert.Equal((0, 1, 1), (actions.Opacity, facts.Opacity, time.Opacity));
            card.SiteWork = SiteWork.Uploading;
            PageRowsPanelAvaloniaTests.Settle(window);
            Assert.Equal((1, narrow ? 0 : 1, 0), (actions.Opacity, facts.Opacity, time.Opacity));
            var icons = actions.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
            Assert.Equal(3, icons.Count);
            Assert.All(icons, b => Assert.InRange(b.TranslatePoint(new Point(b.Bounds.Width, 0), row)!.Value.X, 0, row.Bounds.Width));
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
        }
    });
}
