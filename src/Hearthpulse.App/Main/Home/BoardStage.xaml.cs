using System.Windows;
using System.Windows.Controls;
using Hearthpulse.App.Main.Match;
using Hearthpulse.App.Main.Share;
using Hearthpulse.Core;

namespace Hearthpulse.App.Main.Home;

/// <summary>Home's stage (<c>docs/home-table.md</c>): the last game's table, place, hero and buttons. Its data: <see cref="MainViewModel"/>.</summary>
public partial class BoardStage : UserControl
{
    /// <summary>The page is narrow (<see cref="Infrastructure.PageWidth.Narrow"/>): smaller tokens, hero and place.</summary>
    public static readonly DependencyProperty IsNarrowProperty = DependencyProperty.Register(
        nameof(IsNarrow), typeof(bool), typeof(BoardStage), new PropertyMetadata(false));

    public BoardStage() => InitializeComponent();

    public bool IsNarrow { get => (bool)GetValue(IsNarrowProperty); private set => SetValue(IsNarrowProperty, value); }

    /// <summary>The 3D board has to be downloaded first: the window opens the setting that shows it.</summary>
    public event Action? Replay3DSetupRequested;

    /// <summary>The columns by the page's width: narrow, the buttons take the room they need and the text gives way.</summary>
    internal void Fit(bool narrow, bool small, double side)
    {
        IsNarrow = narrow;
        var star = new GridLength(1, GridUnitType.Star);
        StageGame.Margin = StageWelcome.Margin = new Thickness(side, 0, side, 0);
        ActionsColumn.Width = narrow ? GridLength.Auto : star;
        WelcomeColumn.Width = small ? GridLength.Auto : star;
    }

    private void OnShare(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel model && model.HomeBoardShare() is { } share)
        {
            ShareWindow.Open(Window.GetWindow(this), share);
        }
    }

    private void OnWatch(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel model)
        {
            return;
        }

        if (model.HomeWatchReady)
        {
            WatchAsync(model).Forget("3D replay window from Home");
            return;
        }

        model.PrepareHomeReplay3D();
        Replay3DSetupRequested?.Invoke();
    }

    private async Task WatchAsync(MainViewModel model)
    {
        if (await model.HomeReplay3DAsync().ConfigureAwait(true) is { } replay)
        {
            ReplayPlayerWindow.Open(replay, Window.GetWindow(this));
        }
    }
}
