using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Hearthpulse.Core;

namespace Hearthpulse.App.Main.Stats;

/// <summary>The Tavern Brawl page: this week's Brawl, hs-manacost.ru article and copyable decks, and the player's own results.</summary>
public partial class BrawlView : UserControl
{
    public BrawlView() => InitializeComponent();

    private void OnCopyDeck(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: BrawlDeckRow row } || DataContext is not MainViewModel vm)
        {
            return;
        }

        try
        {
            Clipboard.SetText(row.Code);
            vm.MarkBrawlDeckCopied(row);
        }
        catch (ExternalException ex)
        {
            Diag.Debug($"Brawl deck clipboard busy: {ex.Message}");
        }
    }
}
