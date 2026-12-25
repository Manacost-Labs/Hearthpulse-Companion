using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Hearthpulse.App.Main.Share;

namespace Hearthpulse.App.Main.Match;

/// <summary>
/// The match page's head: the way back, the game, its star, "Share" and the 3D button (<see cref="MatchViewModel"/>). Same
/// tree as the Avalonia head.
/// </summary>
public partial class MatchHead : UserControl
{
    public MatchHead() => InitializeComponent();

    /// <summary>"Screenshot" of the menu: the page draws its tab.</summary>
    public event Action? ScreenshotRequested;

    /// <summary>"Share": its menu opens under it on a click.</summary>
    private void OnShareMenu(object sender, RoutedEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu } button)
        {
            menu.DataContext = DataContext;
            menu.PlacementTarget = button;
            menu.Placement = PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    /// <summary>The same menu by a right click: a menu is outside the tree and gets the page's data here too.</summary>
    private void OnShareMenuOpening(object sender, ContextMenuEventArgs e)
    {
        if (sender is Button { ContextMenu: { } menu })
        {
            menu.DataContext = DataContext;
        }
    }

    private void OnScreenshot(object sender, RoutedEventArgs e) => ScreenshotRequested?.Invoke();

    /// <summary>The final board of a Battlegrounds game as a picture (owner, 2026-12-21).</summary>
    private void OnBoardImage(object sender, RoutedEventArgs e)
    {
        if ((DataContext as MatchViewModel)?.BoardShare() is { } share)
        {
            ShareWindow.Open(Window.GetWindow(this), share);
        }
    }
}
