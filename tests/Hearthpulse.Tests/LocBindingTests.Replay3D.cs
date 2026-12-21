using Avalonia.Controls;
using Avalonia.Threading;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Replay3D;
using Hearthpulse.UI.Main.Match;

namespace Hearthpulse.Tests;

public sealed partial class LocBindingTests
{
    /// <summary>
    /// The 3D replay's window (docs/replay-3d.md) loads and binds in Avalonia: without the asset pack it shows the notice
    /// with the build command and "Check again" instead of the web view; without a web view it offers the browser.
    /// </summary>
    [Fact]
    public void Replay3D_window_shows_its_notice_in_place_of_the_page() => Headless.Run(() =>
    {
        Loc.Instance.SetLanguage(Loc.English);
        var theme = Theme();
        var root = Directory.CreateTempSubdirectory("hp-replay3d-ava-").FullName;
        var player = Directory.CreateDirectory(Path.Combine(root, "player")).FullName;
        File.WriteAllText(Path.Combine(player, ReplayPlayerFolders.PlayerPage), "<!doctype html>");
        string? assets = null;
        using var server = new ReplayPlayerServer(new ReplayPlayerSources(() => player, () => assets, Path.Combine(root, "recent"), Path.Combine(root, "saved")));
        var model = new Replay3DViewModel(server, "a.hpr", "Rogue vs Mage", new Uri("http://127.0.0.1:1/t/app.html"), ReplayPlayerState.NoAssets, null)
        {
            Background = UI.Infrastructure.BackgroundWork.Inline,
        };
        var window = new ReplayPlayerWindow(model);
        try
        {
            Show(window);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(model.Title, window.Title);
            Assert.Equal(960, window.MinWidth);
            Assert.Equal(600, window.MinHeight);
            Assert.False(Named<ContentControl>(window, "WebHost").IsVisible);
            Assert.Null(window.Web);
            var command = Named<TextBox>(window, "BuildCommandBox");
            Assert.True(command.IsEffectivelyVisible);
            Assert.True(command.IsReadOnly);
            Assert.Equal(model.BuildCommand, command.Text);
            Assert.True(Named<Button>(window, "CheckAgainButton").IsEffectivelyVisible);
            var browser = Named<Button>(window, "BrowserButton");
            Assert.False(browser.IsVisible);
            Assert.Equal(Loc.T("Replay3D.OpenInBrowser"), browser.Content);

            // No web view on this computer (set before the pack shows up, so no web view is started here).
            model.WebViewMissing = true;
            Directory.CreateDirectory(Path.Combine(root, "pack"));
            File.WriteAllText(Path.Combine(root, "pack", ReplayPlayerFolders.PackIndex), "{}");
            assets = Path.Combine(root, "pack");
            model.CheckAgain.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.True(browser.IsEffectivelyVisible);
            Assert.False(command.IsVisible);
            Assert.Null(window.Web);
        }
        finally
        {
            window.Close();
            Avalonia.Application.Current!.Styles.Remove(theme);
            Directory.Delete(root, recursive: true);
        }
    });
}
