using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Hearthpulse.Core;
using Hearthpulse.UI.Infrastructure;

namespace Hearthpulse.UI.Main;

/// <summary>
/// The library's Share copy and an uploaded game's link go to the clipboard here, while the main view has its model:
/// the match page's header shares and uploads too, and the History page (its library view) may never have been opened.
/// </summary>
public partial class MainView
{
    private void AttachClipboard(MainViewModel model, bool listen)
    {
        var library = model.Library;
        library.ShareFileRequested -= OnShareFile;
        library.CopyLinkRequested -= OnCopyLink;
        if (listen)
        {
            library.ShareFileRequested += OnShareFile;
            library.CopyLinkRequested += OnCopyLink;
        }
    }

    private void OnShareFile(string path) => ShareFileAsync(path).Forget("Replay share clipboard");

    /// <summary>An uploaded replay's link (plan 2.2); the status line shows it too.</summary>
    private void OnCopyLink(string url) => (TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(url) ?? Task.CompletedTask).Forget("Replay link clipboard");

    private async Task ShareFileAsync(string path)
    {
        if (_viewModel?.Library is not { } model)
        {
            return;
        }

        // The file itself where the platform's clipboard takes files; otherwise its folder opens with it selected
        // (never its path on the clipboard: that holds the system user's name).
        try
        {
            if (TopLevel.GetTopLevel(this) is { Clipboard: { } clipboard } top && await top.StorageProvider.TryGetFileFromPathAsync(path) is { } file)
            {
                await clipboard.SetFileAsync(file);
                model.ShareDone(copied: true);
                return;
            }
        }
        catch (Exception ex) when (ex is NotSupportedException or NotImplementedException or InvalidOperationException
                                       or System.Runtime.InteropServices.ExternalException)
        {
            Diag.Debug($"The clipboard took no file ({ex.Message}): showing it in its folder");
        }

        model.ShareInFolder(path);
    }
}
