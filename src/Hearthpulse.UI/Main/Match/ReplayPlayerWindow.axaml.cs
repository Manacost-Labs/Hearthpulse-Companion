using Avalonia;
using Avalonia.Controls;

namespace Hearthpulse.UI.Main.Match;

/// <summary>
/// The 3D replay's window (<c>docs/replay-3d.md</c>), as WPF's: the player's page (<see cref="ReplayPlayerView"/>) in a
/// window of its own, for a second screen. One window per game: pressing "3D replay" again brings it up.
/// </summary>
public partial class ReplayPlayerWindow : Window
{
    private static readonly Dictionary<string, ReplayPlayerWindow> OpenWindows = new(StringComparer.Ordinal);

    /// <summary>For the XAML loader only.</summary>
    public ReplayPlayerWindow() => InitializeComponent();

    public ReplayPlayerWindow(Replay3DViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        InitializeComponent();
        DataContext = model;
        Closed += (_, _) =>
        {
            OpenWindows.Remove(model.Key);
            Player.Release();
        };
    }

    /// <summary>Opens the game's window, or brings up the one already open for it.</summary>
    public static ReplayPlayerWindow Open(Replay3DViewModel model, Window? owner)
    {
        ArgumentNullException.ThrowIfNull(model);
        if (OpenWindows.TryGetValue(model.Key, out var open))
        {
            if (open.WindowState == WindowState.Minimized)
            {
                open.WindowState = WindowState.Normal;
            }

            open.Activate();
            return open;
        }

        // Not owned: the replay is a window of its own (the taskbar, another screen), not kept above the main one.
        var window = new ReplayPlayerWindow(model);
        if (owner is { IsVisible: true })
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            var scale = owner.RenderScaling;
            window.Position = new PixelPoint(
                owner.Position.X + (int)Math.Max(0, (owner.Bounds.Width - window.Width) / 2 * scale),
                owner.Position.Y + (int)Math.Max(0, (owner.Bounds.Height - window.Height) / 2 * scale));
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        OpenWindows[model.Key] = window;
        window.Show();
        return window;
    }

    /// <summary>The web view on screen (null before the page or without one), for the render check.</summary>
    internal NativeWebView? Web => Player.Web;
}
