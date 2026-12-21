using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Hearthpulse.UI.Main.Pages;

/// <summary>
/// The Collection page: every card with the copies owned, expansion completion, hero skins, coins and card backs read from
/// the game (docs/collection-page.md). Its data: <see cref="MainViewModel"/>.
/// </summary>
public partial class CollectionPage : UserControl
{
    public CollectionPage()
    {
        InitializeComponent();
        // Tunnel: before the text box, which would keep Esc.
        CardSearch.AddHandler(KeyDownEvent, OnCardSearchKey, RoutingStrategies.Tunnel);
    }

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
