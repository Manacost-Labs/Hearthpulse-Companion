using System.Windows;
using System.Windows.Controls;

namespace Hearthpulse.App.Infrastructure;

/// <summary>
/// Two cards side by side that stand one under the other in a narrow page: <c>i:StackBelow.Width="640"</c> on their grid
/// moves everything right of its first column to a row below, <c>i:StackBelow.Gap</c> under it (24, as between the cards
/// of a page), while the grid is narrower. The Avalonia twin is
/// <c>i:Tight.Below</c> with the classes <c>statsPair</c> and <c>deckColumns</c>.
/// </summary>
public static class StackBelow
{
    /// <summary>The width under which the grid's cards stack; 0 (the default) never.</summary>
    public static readonly DependencyProperty WidthProperty =
        DependencyProperty.RegisterAttached("Width", typeof(double), typeof(StackBelow), new PropertyMetadata(0.0, OnWidthChanged));

    public static readonly DependencyProperty GapProperty =
        DependencyProperty.RegisterAttached("Gap", typeof(double), typeof(StackBelow), new PropertyMetadata(24.0));

    /// <summary>The margin a stacked child goes back to.</summary>
    private static readonly DependencyProperty HomeMarginProperty =
        DependencyProperty.RegisterAttached("HomeMargin", typeof(Thickness), typeof(StackBelow));

    /// <summary>The column a stacked child goes back to; -1 while it stands in it.</summary>
    private static readonly DependencyProperty HomeColumnProperty =
        DependencyProperty.RegisterAttached("HomeColumn", typeof(int), typeof(StackBelow), new PropertyMetadata(-1));

    public static double GetWidth(Grid grid) => (double)grid.GetValue(WidthProperty);

    public static void SetWidth(Grid grid, double value) => grid.SetValue(WidthProperty, value);

    public static double GetGap(Grid grid) => (double)grid.GetValue(GapProperty);

    public static void SetGap(Grid grid, double value) => grid.SetValue(GapProperty, value);

    private static void OnWidthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is Grid grid)
        {
            grid.SizeChanged -= OnSizeChanged;
            grid.SizeChanged += OnSizeChanged;
        }
    }

    private static void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        var grid = (Grid)sender;
        var stack = e.NewSize.Width < GetWidth(grid);
        if (stack && grid.RowDefinitions.Count == 0)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }

        foreach (var child in grid.Children.OfType<FrameworkElement>())
        {
            var home = (int)child.GetValue(HomeColumnProperty);
            if (stack == home >= 0)
            {
                continue;
            }

            var column = stack ? Grid.GetColumn(child) : home;
            child.SetValue(HomeColumnProperty, stack ? column : -1);
            Grid.SetColumn(child, stack ? 0 : column);
            Grid.SetColumnSpan(child, stack ? grid.ColumnDefinitions.Count : 1);
            if (column == 0)
            {
                continue;
            }

            Grid.SetRow(child, stack ? 1 : 0);
            if (stack)
            {
                child.SetValue(HomeMarginProperty, child.Margin);
                child.Margin = new Thickness(0, GetGap(grid), 0, 0);
            }
            else
            {
                child.Margin = (Thickness)child.GetValue(HomeMarginProperty);
            }
        }
    }
}
