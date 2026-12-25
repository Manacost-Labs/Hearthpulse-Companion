using Avalonia.Controls;
using Avalonia.Interactivity;
using Hearthpulse.Core;
using Hearthpulse.UI.Main.Match;
using Hearthpulse.UI.Main.Share;

namespace Hearthpulse.UI.Main.Home;

/// <summary>A stage of a page (<c>docs/home-table.md</c>): a game's table, place, hero and buttons. Its data: <see cref="StageViewModel"/>.</summary>
public partial class BoardStage : UserControl
{
    public BoardStage() => InitializeComponent();

    /// <summary>The 3D board has to be downloaded first: the view opens the setting that shows it.</summary>
    public event Action? Replay3DSetupRequested;

    /// <summary>The columns by the page's width: narrow, the buttons take the room they need and the text gives way.</summary>
    internal void Fit(bool narrow, bool small)
    {
        StageGame.ColumnDefinitions[2].Width = narrow ? GridLength.Auto : GridLength.Star;
        StageWelcome.ColumnDefinitions[2].Width = small ? GridLength.Auto : GridLength.Star;
    }

    /// <summary>The page's own buttons on the stage (the deck page), after the stage's.</summary>
    internal void AddActions(Control actions) => StageActions.Children.Add(actions);

    private void OnShare(object? sender, RoutedEventArgs e)
    {
        if (DataContext is StageViewModel model && model.BoardShare() is { } share)
        {
            ShareWindow.Open(this, share);
        }
    }

    private void OnWatch(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not StageViewModel model)
        {
            return;
        }

        if (model.WatchReady)
        {
            WatchAsync(model).Forget("3D replay window from a stage");
            return;
        }

        model.PrepareReplay3D();
        Replay3DSetupRequested?.Invoke();
    }

    private async Task WatchAsync(StageViewModel model)
    {
        if (await model.Replay3DAsync().ConfigureAwait(true) is { } replay)
        {
            ReplayPlayerWindow.Open(replay, TopLevel.GetTopLevel(this) as Window);
        }
    }
}
