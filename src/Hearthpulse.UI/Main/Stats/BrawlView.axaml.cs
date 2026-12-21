using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Hearthpulse.Core;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main.Stats;

/// <summary>The Tavern Brawl page: this week's Brawl, hs-manacost.ru article and copyable decks, and the player's own results.</summary>
public partial class BrawlView : UserControl
{
    public BrawlView() => InitializeComponent();

    private void OnCopyDeck(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: BrawlDeckRow row } || DataContext is not MainViewModel vm)
        {
            return;
        }

        CopyDeckAsync(row, vm).Forget("Brawl deck clipboard");
    }

    private async Task CopyDeckAsync(BrawlDeckRow row, MainViewModel vm)
    {
        if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
        {
            return;
        }

        try
        {
            await clipboard.SetTextAsync(row.Code);
            vm.MarkBrawlDeckCopied(row);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException
                                   or InvalidOperationException or ArgumentException or ExternalException)
        {
            Diag.Debug($"Brawl deck clipboard busy: {ex.Message}");
        }
    }
}
