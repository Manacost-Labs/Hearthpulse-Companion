using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Pages;

/// <summary>
/// The Collection page: every card with the copies owned, expansion completion, hero skins, coins and card backs read from
/// the game (docs/collection-page.md). Its data: <see cref="MainViewModel"/>.
/// </summary>
public partial class CollectionPage : UserControl
{
    /// <summary>The top bar's part of the page, which only the stage's light fills; the first row of the page's grid.</summary>
    private const double TopBar = 52;

    private readonly TranslateTransform _stageShift = new();

    public CollectionPage()
    {
        InitializeComponent();
        StageLightPicture.RenderTransform = _stageShift;
        SizeChanged += (_, e) => PageWidth.Fit(Table, e.NewSize.Width);
        // Tunnel: before the text box, which would keep Esc.
        CardSearch.AddHandler(KeyDownEvent, OnCardSearchKey, RoutingStrategies.Tunnel);
    }

    private void OnHeadSized(object? sender, SizeChangedEventArgs e) => StageLight.Height = TopBar + e.NewSize.Height;

    /// <summary>The light goes up with the stage it lies under.</summary>
    private void OnScrolled(object? sender, ScrollChangedEventArgs e) => _stageShift.Y = -Scroller.Offset.Y;

    /// <summary>Esc in the card search clears it.</summary>
    private void OnCardSearchKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None && DataContext is MainViewModel { HasCollectionCardSearch: true } model)
        {
            model.CollectionCardSearch = string.Empty;
            e.Handled = true;
        }
    }

    /// <summary>The search box's ✕: the text goes, the focus stays in the box.</summary>
    private void OnClearCardSearch(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel model)
        {
            model.CollectionCardSearch = string.Empty;
        }

        CardSearch.Focus();
    }
}
