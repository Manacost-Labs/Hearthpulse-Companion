using System.Runtime.InteropServices;
using System.Windows;

namespace Hearthpulse.App.Main;

/// <summary>
/// The library's Share copy and an uploaded game's link go to the clipboard here, for the whole window's life: the
/// match page's header shares and uploads too, and the History page (its library view) may never have been opened.
/// </summary>
public partial class MainWindow
{
    private void AttachClipboard(bool listen)
    {
        var library = _viewModel.Library;
        library.ShareFileRequested -= OnShareFile;
        library.CopyLinkRequested -= OnCopyLink;
        if (listen)
        {
            library.ShareFileRequested += OnShareFile;
            library.CopyLinkRequested += OnCopyLink;
        }
    }

    /// <summary>An uploaded replay's link (plan 2.2); the status line shows it too, so a busy clipboard loses nothing.</summary>
    private static void OnCopyLink(string url)
    {
        try
        {
            Clipboard.SetText(url);
        }
        catch (ExternalException)
        {
            // Another program holds the clipboard: the link is in the status line.
        }
    }

    /// <summary>Share: the replay's copy on the clipboard as a file, to paste into a chat.</summary>
    private void OnShareFile(string path)
    {
        try
        {
            Clipboard.SetFileDropList([path]);
            _viewModel.Library.ShareDone(copied: true);
        }
        catch (ExternalException)
        {
            _viewModel.Library.ShareDone(copied: false);
        }
    }
}
