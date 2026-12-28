using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;

namespace Hearthpulse.App.Main.Pages;

public partial class AchievementsPage : UserControl
{
    public AchievementsPage() => InitializeComponent();

    /// <summary>The page's whole height, for a render that shows all of it.</summary>
    internal double FullHeight => StageLighting.TopBar + Scroller.ExtentHeight;

    /// <summary>The page fits its width before it is measured: SizeChanged would lay it out twice, first in the old look.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (double.IsFinite(constraint.Width))
        {
            var side = PageWidth.Fit(this, constraint.Width);
            AchievementsStage.Margin = new Thickness(side, 0, side, 16);
            AchievementsContent.Margin = new Thickness(side, 0, side, 64);
        }

        var size = base.MeasureOverride(constraint);
        return StageLighting.Reach(StageLight, Head) ? base.MeasureOverride(constraint) : size;
    }

    /// <summary>The stage grew or shrank at the same width: the book came, or the page is empty.</summary>
    private void OnHeadSized(object sender, SizeChangedEventArgs e) => StageLighting.Reach(StageLight, Head);

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object sender, ScrollChangedEventArgs e) => StageShift.Y = -e.VerticalOffset;

    public void ShowBrowse()
    {
        UpdateLayout();
        BrowseCard.BringIntoView();
    }

    private void OnCategory(object sender, RoutedEventArgs e) =>
        _ = Dispatcher.BeginInvoke(ShowBrowse, DispatcherPriority.Loaded);

    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && SearchBox.Text.Length > 0)
        {
            if (DataContext is MainViewModel vm)
            {
                vm.ClearAchievementSearch.Execute(null);
            }

            e.Handled = true;
        }
    }

    private void OnStar(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: AchievementRow { Tracked: true } row } star)
        {
            return;
        }

        if (!TrackedList.IsAncestorOf(star))
        {
            if (row.Secret && star.IsKeyboardFocused)
            {
                star.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
            }

            return;
        }

        var index = TrackedList.Items.IndexOf(row);
        _ = Dispatcher.BeginInvoke(() => FocusTrackedStar(index), DispatcherPriority.Loaded);
    }

    private void FocusTrackedStar(int index)
    {
        var count = TrackedList.Items.Count;
        if (count > 0 && TrackedList.ItemContainerGenerator.ContainerFromIndex(Math.Clamp(index, 0, count - 1)) is DependencyObject container
            && Find<Button>(container) is { } next)
        {
            Keyboard.Focus(next);
            return;
        }

        if (TrackedCard.IsVisible)
        {
            KeyboardNavigation.SetIsTabStop(TrackedHead, false);
            TrackedHead.Focusable = true;
            Keyboard.Focus(TrackedHead);
            return;
        }

        Keyboard.Focus(SearchBox);
    }

    private static T? Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as T ?? Find<T>(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
