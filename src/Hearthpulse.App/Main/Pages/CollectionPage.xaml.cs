using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Home;

namespace Hearthpulse.App.Main.Pages;

/// <summary>
/// The Collection page: every card with the copies owned, expansion completion, hero skins, coins and card backs read from
/// the game (docs/collection-page.md). Its data: <see cref="MainViewModel"/>.
/// </summary>
public partial class CollectionPage : UserControl
{
    public CollectionPage() => InitializeComponent();

    /// <summary>The page's whole height, for a render that shows all of it.</summary>
    internal double FullHeight => StageLighting.TopBar + Scroller.ExtentHeight;

    /// <summary>The page fits its width before it is measured: SizeChanged would lay it out twice, first in the old look.</summary>
    protected override Size MeasureOverride(Size constraint)
    {
        if (double.IsFinite(constraint.Width))
        {
            var side = PageWidth.Fit(this, constraint.Width);
            Choices.Margin = new Thickness(side - 12, 0, side, 8);
            CollectionStage.Margin = new Thickness(side, 4, side, 8);
            CollectionBody.Margin = new Thickness(side, 0, side, 64);
        }

        var size = base.MeasureOverride(constraint);
        return StageLighting.Reach(StageLight, Head) ? base.MeasureOverride(constraint) : size;
    }

    /// <summary>The stage grew or shrank at the same width: another tab on it.</summary>
    private void OnHeadSized(object sender, SizeChangedEventArgs e) => StageLighting.Reach(StageLight, Head);

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object sender, ScrollChangedEventArgs e) => StageShift.Y = -e.VerticalOffset;

    /// <summary>Esc in the card search clears it.</summary>
    private void OnCardSearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None && DataContext is MainViewModel { HasCollectionCardSearch: true } model)
        {
            model.CollectionCardSearch = string.Empty;
            e.Handled = true;
        }
    }

    /// <summary>The search box's ✕: the text goes, the focus stays in the box.</summary>
    private void OnClearCardSearch(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel model)
        {
            model.CollectionCardSearch = string.Empty;
        }

        CardSearch.Focus();
    }
}
