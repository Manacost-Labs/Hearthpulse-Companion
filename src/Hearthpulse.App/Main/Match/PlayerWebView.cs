using System.Windows.Input;
using Microsoft.Web.WebView2.Wpf;

namespace Hearthpulse.App.Main.Match;

/// <summary>
/// The 3D replay's web view with the player's keys left to the page (<c>docs/replay-3d.md</c>, "In the app's colours"):
/// the WPF control raises a key the page has focus for as WPF's own KeyDown, and an ancestor that handles it (the match
/// page's scroll viewer scrolling on an arrow) takes it from the page. The arrows, Home/End, Page Up/Down and Space stay
/// the page's (a step, a turn, play); Esc in the page's full screen leaves it; Ctrl+Tab moves the app's focus on; Esc and
/// Alt+Left otherwise go on to the app (back).
/// </summary>
internal sealed class PlayerWebView : WebView2
{
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        if (IsPageKey(key, modifiers) || (key == Key.Escape && CoreWebView2 is { ContainsFullScreenElement: true }))
        {
            // Neither handled nor raised to WPF: the page gets the key.
            return;
        }

        if (key == Key.Tab && (modifiers & ModifierKeys.Control) != 0 && (modifiers & ModifierKeys.Alt) == 0)
        {
            e.Handled = MoveFocus(new TraversalRequest((modifiers & ModifierKeys.Shift) != 0 ? FocusNavigationDirection.Previous : FocusNavigationDirection.Next));
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    /// <summary>The player's own keys: a step, a turn, the ends, play; not with Alt (Alt+Left is the app's "back").</summary>
    internal static bool IsPageKey(Key key, ModifierKeys modifiers) =>
        (modifiers & (ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Windows)) == 0
        && key is Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End or Key.PageUp or Key.PageDown or Key.Space;
}
