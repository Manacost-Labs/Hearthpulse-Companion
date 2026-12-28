using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Pages;

public partial class AchievementsPage : UserControl
{
    /// <summary>The top bar's part of the page, which only the stage's light fills; the first row of the page's grid.</summary>
    private const double TopBar = 52;

    private readonly TranslateTransform _stageShift = new();

    public AchievementsPage()
    {
        InitializeComponent();
        StageLightPicture.RenderTransform = _stageShift;
        SizeChanged += (_, e) => PageWidth.Fit(Table, e.NewSize.Width);
    }

    public void ShowBrowse() => BrowseCard.BringIntoView();

    private void OnHeadSized(object? sender, SizeChangedEventArgs e) => StageLight.Height = TopBar + e.NewSize.Height;

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object? sender, ScrollChangedEventArgs e) => _stageShift.Y = -Scroller.Offset.Y;

    private void OnCategory(object? sender, RoutedEventArgs e) => Dispatcher.UIThread.Post(ShowBrowse, DispatcherPriority.Loaded);

    private void OnSearchKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && !string.IsNullOrEmpty(SearchBox.Text))
        {
            if (DataContext is MainViewModel vm)
            {
                vm.ClearAchievementSearch.Execute(null);
            }

            e.Handled = true;
        }
    }

    private void OnStar(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: AchievementRow { Tracked: true } row } star)
        {
            return;
        }

        if (!TrackedList.IsVisualAncestorOf(star))
        {
            if (row.Secret && star.IsFocused)
            {
                TopLevel.GetTopLevel(star)?.FocusManager?.TryMoveFocus(NavigationDirection.Next);
            }

            return;
        }

        var index = TrackedList.Items.IndexOf(row);
        Dispatcher.UIThread.Post(() => FocusTrackedStar(index), DispatcherPriority.Loaded);
    }

    private void FocusTrackedStar(int index)
    {
        var count = TrackedList.ItemCount;
        if (count > 0 && TrackedList.ContainerFromIndex(Math.Clamp(index, 0, count - 1)) is { } container
            && container.GetVisualDescendants().OfType<Button>().FirstOrDefault() is { } next)
        {
            next.Focus(NavigationMethod.Tab);
            return;
        }

        if (TrackedCard.IsEffectivelyVisible)
        {
            TrackedHead.IsTabStop = false;
            TrackedHead.Focusable = true;
            TrackedHead.Focus(NavigationMethod.Tab);
            return;
        }

        SearchBox.Focus(NavigationMethod.Tab);
    }
}
