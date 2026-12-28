using System.Windows;
using Hearthpulse.Core;
using Hearthpulse.App.Main.Share;

namespace Hearthpulse.App.Main.Pages;

/// <summary>"Session recap" under the last games (TASK-2026-11-07-growth-app): the share window of the latest session.</summary>
public partial class OverviewPage
{
    private bool _readingRecap;

    private void OnSessionRecap(object sender, RoutedEventArgs e)
    {
        if (!_readingRecap && DataContext is MainViewModel model)
        {
            OpenRecapAsync(model).Forget("Session recap");
        }
    }

    private async Task OpenRecapAsync(MainViewModel model)
    {
        _readingRecap = true;
        try
        {
            var recap = await model.SessionRecapShareAsync();
            if (IsLoaded && IsVisible && DataContext == model)
            {
                ShareWindow.Open(Window.GetWindow(this), recap);
            }
        }
        finally
        {
            _readingRecap = false;
        }
    }
}
