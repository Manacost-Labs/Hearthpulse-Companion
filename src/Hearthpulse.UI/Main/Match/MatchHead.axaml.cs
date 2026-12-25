using Avalonia.Controls;
using Avalonia.Interactivity;
using Hearthpulse.UI.Main.Share;

namespace Hearthpulse.UI.Main.Match;

/// <summary>The match page's head (docs/home-table.md): the way back, the result, the game, the star, "Share" and the 3D board.</summary>
public partial class MatchHead : UserControl
{
    public MatchHead() => InitializeComponent();

    /// <summary>"Screenshot" of the menu: the page draws its tab.</summary>
    public event Action? ScreenshotRequested;

    private void OnScreenshot(object? sender, RoutedEventArgs e) => ScreenshotRequested?.Invoke();

    /// <summary>The final board of a Battlegrounds game as a picture (owner, 2026-12-21).</summary>
    private void OnBoardImage(object? sender, RoutedEventArgs e)
    {
        if ((DataContext as MatchViewModel)?.BoardShare() is { } share)
        {
            ShareWindow.Open(this, share);
        }
    }
}
