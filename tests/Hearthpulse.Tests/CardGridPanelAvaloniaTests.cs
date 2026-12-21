using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Hearthpulse.UI.Controls;

namespace Hearthpulse.Tests;

/// <summary>
/// The Avalonia grid panel of the card browser (the twin of the WPF CardGridPanelTests): the page keeps the height of the
/// whole grid while only the cells near what it shows are built, the cells a few screens away are let go however far the
/// page scrolls, every cell stands in its grid place, and the children keep the list's order.
/// </summary>
[Collection(nameof(GlobalLanguage))]
public sealed class CardGridPanelAvaloniaTests
{
    private const double Header = 300;
    private const double CellWidth = 100;
    private const double CellHeight = 150;
    private const int Count = 4000;

    [Fact]
    public void Cells_near_the_viewport_are_built_and_the_far_ones_let_go() => LocBindingTests.Headless.Run(() =>
    {
        var theme = PageRowsPanelAvaloniaTests.Theme();
        var items = Enumerable.Range(0, Count).Select(i => $"card {i}").ToList();
        var grid = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new FuncTemplate<Panel?>(() => new CardGridPanel { ItemWidth = CellWidth, ItemHeight = CellHeight }),
            ItemTemplate = new FuncDataTemplate<string>((_, _) => new TextBlock { [!TextBlock.TextProperty] = new Avalonia.Data.Binding() }),
        };
        var page = new ScrollViewer { Content = new StackPanel { Children = { new Border { Height = Header }, grid } } };
        var window = new Window { Content = page, Width = 520, Height = 600 };
        window.Show();
        try
        {
            PageRowsPanelAvaloniaTests.Settle(window);
            var panel = Assert.IsType<CardGridPanel>(grid.ItemsPanelRoot);
            var columns = (int)Math.Floor(panel.Bounds.Width / CellWidth);
            var rows = (Count + columns - 1) / columns;
            var screen = (int)Math.Ceiling(page.Viewport.Height / CellHeight) + 1;

            // The room of every row, with the cells of a few screens built (300 px of the grid show at first).
            Assert.InRange(columns, 4, 5);
            Assert.Equal(Header + (rows * CellHeight), page.Extent.Height);
            Assert.InRange(panel.Built, 2 * columns, 3 * screen * columns);
            Assert.Null(grid.ContainerFromIndex(Count - 1));

            // At the end: its last cells in their places; the first ones let go, the built ones still a few screens' worth.
            page.Offset = new Vector(0, page.Extent.Height - page.Viewport.Height);
            PageRowsPanelAvaloniaTests.Settle(window);
            Assert.Null(grid.ContainerFromIndex(0));
            Assert.InRange(panel.Built, screen * columns, 5 * screen * columns);
            var cellWidth = panel.Bounds.Width / columns;
            foreach (var index in new[] { Count - 1, Count - columns - 1 })
            {
                var cell = Assert.IsType<ContentPresenter>(grid.ContainerFromIndex(index));
                var at = cell.TranslatePoint(default, panel)!.Value;
                Assert.InRange(at.X, ((index % columns) * cellWidth) - 1, ((index % columns) * cellWidth) + 1);
                Assert.Equal((index / columns) * CellHeight, at.Y);
                Assert.Equal($"card {index}", cell.Content);
            }

            // Brought into view from there: the cell is built and its row shown.
            grid.ScrollIntoView(10);
            PageRowsPanelAvaloniaTests.Settle(window);
            var tenth = grid.ContainerFromIndex(10);
            Assert.NotNull(tenth);
            Assert.InRange(tenth.TranslatePoint(default, page)!.Value.Y, -0.5, page.Viewport.Height - CellHeight + 0.5);
            Assert.Null(grid.ContainerFromIndex(Count - 1));

            // The children in list order, each once, whenever it was built.
            var order = panel.Children.Select(grid.IndexFromContainer).ToList();
            Assert.Equal(order.Order(), order);
            Assert.Equal(order.Count, order.Distinct().Count());

            // A new list starts over: its cells only, and the height of its rows.
            grid.ItemsSource = items.Take(7).ToList();
            PageRowsPanelAvaloniaTests.Settle(window);
            Assert.Equal(7, panel.Built);
            Assert.Equal(Header + (Math.Ceiling(7.0 / columns) * CellHeight), page.Extent.Height);
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }
    });
}
