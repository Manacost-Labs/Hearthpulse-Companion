using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;

namespace Hearthpulse.UI.Main.SettingsTabs;

/// <summary>
/// Settings, Data: history, the data folder, where the numbers come from (its data: <see cref="MainViewModel"/>). What
/// only the main window does (saving and applying settings, opening folders, the overlay) the window keeps: this tab's
/// buttons raise events it handles.
/// </summary>
public partial class DataSettings : UserControl
{
    public DataSettings() => InitializeComponent();

    /// <summary>The window's <c>OnReimport</c> for this tab's Click.</summary>
    public event Action<RoutedEventArgs>? ReimportClicked;

    private void RaiseReimportClicked(object? sender, RoutedEventArgs e) => ReimportClicked?.Invoke(e);

    /// <summary>The window's <c>OnOpenData</c> for this tab's Click.</summary>
    public event Action<RoutedEventArgs>? OpenDataClicked;

    private void RaiseOpenDataClicked(object? sender, RoutedEventArgs e) => OpenDataClicked?.Invoke(e);

    /// <summary>The view's save picker for the settings file.</summary>
    public event Action? ExportSettingsClicked;

    private void RaiseExportSettingsClicked(object? sender, RoutedEventArgs e) => ExportSettingsClicked?.Invoke();

    /// <summary>The view's open picker for a settings file.</summary>
    public event Action? ImportSettingsClicked;

    private void RaiseImportSettingsClicked(object? sender, RoutedEventArgs e) => ImportSettingsClicked?.Invoke();

    /// <summary>"Choose folder…" of the 3D replay's asset pack: the folder with <c>current.json</c>.</summary>
    private void OnChooseReplayAssets(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        ChooseReplayAssetsAsync().Forget("3D replay pack picker");
    }

    private async Task ChooseReplayAssetsAsync()
    {
        if (DataContext is not MainViewModel model || TopLevel.GetTopLevel(this)?.StorageProvider is not { CanPickFolder: true } storage)
        {
            return;
        }

        var start = model.Settings.ReplayAssetsDir;
        var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = Loc.T("Settings.Replay3D.ChooseTitle"),
            AllowMultiple = false,
            SuggestedStartLocation = Directory.Exists(start) ? await storage.TryGetFolderFromPathAsync(start) : null,
        });
        if (folders.Count > 0 && folders[0].TryGetLocalPath() is { } path)
        {
            await model.SetReplayAssetsDirAsync(path);
        }
    }
}
