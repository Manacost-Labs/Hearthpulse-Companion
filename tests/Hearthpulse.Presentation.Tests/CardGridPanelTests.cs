using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Controls;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// The grid panel of the card browser (the twin of the Avalonia CardGridPanelAvaloniaTests): the page keeps the height of
/// the whole grid while only the cells near what it shows are built, the cells a few screens away are let go however far
/// the page scrolls, and every cell stands in its grid place.
/// </summary>
public sealed class CardGridPanelTests
{
    private const double Header = 300;
    private const double CellWidth = 100;
    private const double CellHeight = 150;
    private const int Count = 4000;

    [Fact]
    public void Cells_near_the_viewport_are_built_and_the_far_ones_let_go() => WpfThread.RunFresh(() =>
    {
        var items = Enumerable.Range(0, Count).Select(i => $"card {i}").ToList();
        var panelFactory = new FrameworkElementFactory(typeof(CardGridPanel));
        panelFactory.SetValue(CardGridPanel.ItemWidthProperty, CellWidth);
        panelFactory.SetValue(CardGridPanel.ItemHeightProperty, CellHeight);
        var grid = new ItemsControl
        {
            ItemsSource = items,
            ItemsPanel = new ItemsPanelTemplate(panelFactory),
            ItemTemplate = (DataTemplate)XamlReader.Parse(
                "<DataTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\"><TextBlock Text=\"{Binding}\" /></DataTemplate>"),
        };
        var content = new StackPanel();
        content.Children.Add(new Border { Height = Header });
        content.Children.Add(grid);
        var page = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var window = new Window
        {
            Content = page, Width = 520, Height = 600, Left = -20000, Top = -20000, ShowActivated = false,
            WindowStyle = WindowStyle.None, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
        };
        window.Show();
        try
        {
            Pump();
            var panel = Descendant<CardGridPanel>(grid)!;
            var columns = (int)Math.Floor(panel.ActualWidth / CellWidth);
            var rows = (Count + columns - 1) / columns;
            var screen = (int)Math.Ceiling(page.ViewportHeight / CellHeight) + 1;

            // The room of every row, with the cells of a few screens built (300 px of the grid show at first).
            Assert.InRange(columns, 4, 5);
            Assert.Equal(Header + (rows * CellHeight), page.ExtentHeight);
            Assert.InRange(panel.Built, 2 * columns, 3 * screen * columns);
            Assert.Null(grid.ItemContainerGenerator.ContainerFromIndex(Count - 1));

            // At the end: its last cells in their places; the first ones let go, the built ones still a few screens' worth.
            page.ScrollToEnd();
            Pump();
            Assert.Null(grid.ItemContainerGenerator.ContainerFromIndex(0));
            Assert.InRange(panel.Built, screen * columns, 5 * screen * columns);
            var cellWidth = panel.ActualWidth / columns;
            foreach (var index in new[] { Count - 1, Count - columns - 1 })
            {
                var cell = (FrameworkElement)grid.ItemContainerGenerator.ContainerFromIndex(index);
                var at = cell.TranslatePoint(default, panel);
                Assert.InRange(at.X, ((index % columns) * cellWidth) - 1, ((index % columns) * cellWidth) + 1);
                Assert.Equal((index / columns) * CellHeight, at.Y);
                Assert.Equal($"card {index}", cell.DataContext);
            }

            // A new list starts over: its cells only, and the height of its rows.
            grid.ItemsSource = items.Take(7).ToList();
            Pump();
            Assert.Equal(7, panel.Built);
            Assert.Equal(Header + (Math.Ceiling(7.0 / columns) * CellHeight), page.ExtentHeight);
        }
        finally
        {
            window.Close();
        }
    });

    private static T? Descendant<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as T ?? Descendant<T>(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Runs the dispatcher until it is idle: the layout and the cells built at background priority.</summary>
    private static void Pump()
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
