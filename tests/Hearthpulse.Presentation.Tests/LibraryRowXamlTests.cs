using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;
using Hearthpulse.App.Main.Match;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Replay;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The WPF row of History by its page's width: the whole table inside it, the time in its column or in the caption, the
/// game's buttons unseen until asked for and then in the time's or the caption's place. The Avalonia twin is
/// LocBindingTests.Library.
/// </summary>
public sealed class LibraryRowXamlTests
{
    [Theory]
    [InlineData(1010)]
    [InlineData(790)]
    [InlineData(600)]
    public void A_row_follows_the_pages_width_and_shows_its_buttons_on_demand(double page) => WpfThread.RunFresh(() =>
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(ThemeEngine.Build(ThemePalette.Resolve("Tavern", 0, 0, 1)));
        var view = new ReplayLibraryView();
        var card = new LibraryCard(ReplayShelf.Recent, "a.hpr", "key", battlegrounds: true) { Title = "Hero", Caption = "14 ходов, уровень 5, 27 мин", Time = "12:49", Place = "1", ResultKey = "Win" };
        card.SetTable(() => new HomeTable([.. Enumerable.Range(1, 7).Select(i => new StripMinion(new MinionFace("BG21_00" + i, 136, 63, i % 2 == 0), "Minion " + i))], [], string.Empty, string.Empty));
        // In a presenter: a template's triggers work only there.
        var row = new ContentPresenter { Content = card, ContentTemplate = (DataTemplate)view.FindResource("LibraryCard") };
        // The row reaches 16 past the page's column on both sides.
        var width = page - (2 * PageWidth.Fit(row, page)) + 32;
        Layout(row, width);

        var board = Descendants(row).OfType<BoardStrip>().Single();
        Assert.Equal(7, board.Minions!.Count);
        var right = board.TranslatePoint(new Point(board.ActualWidth, 0), row).X;
        Assert.True(board.ActualWidth > 300 && right <= width - 15.5, $"{page}: the board is {board.ActualWidth} wide and ends at {right} of {width}");
        Assert.Equal(card.TableTitle, AutomationProperties.GetName(board));

        var narrow = page < PageWidth.Narrow;
        var facts = Descendants(row).OfType<TextBlock>().Single(t => t.Name == "Facts");
        Assert.Equal(narrow ? card.CaptionNarrow : card.Caption, facts.Text);
        var time = Descendants(row).OfType<StackPanel>().Single(t => t.Name == "Time");
        Assert.Equal(narrow ? Visibility.Collapsed : Visibility.Visible, time.Visibility);

        var actions = Descendants(row).OfType<ContentPresenter>().Single(t => t.Name == "Actions");
        Assert.Equal((0, 1, 1), (actions.Opacity, facts.Opacity, time.Opacity));
        card.SiteWork = SiteWork.Uploading;
        Layout(row, width);
        Assert.Equal((1, narrow ? 0 : 1, 0), (actions.Opacity, facts.Opacity, time.Opacity));
        var icons = Descendants(actions).OfType<Button>().Where(b => b.Visibility == Visibility.Visible).ToList();
        Assert.Equal(3, icons.Count);
        // The buttons stand clear of the table.
        var end = icons[^1].TranslatePoint(new Point(icons[^1].ActualWidth, 0), row).X;
        Assert.True(narrow ? end <= board.TranslatePoint(default, row).X + (page < PageWidth.Small ? width : 0) : end <= width, $"{page}: the buttons end at {end}");
        Assert.Contains(icons[2].Content, new object[] { card.SiteGlyph });
    });

    private static void Layout(FrameworkElement row, double width)
    {
        for (var pass = 0; pass < 2; pass++)
        {
            row.Measure(new Size(width, double.PositiveInfinity));
            row.Arrange(new Rect(new Size(width, row.DesiredSize.Height)));
            row.UpdateLayout();
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child))
            {
                yield return below;
            }
        }
    }
}
