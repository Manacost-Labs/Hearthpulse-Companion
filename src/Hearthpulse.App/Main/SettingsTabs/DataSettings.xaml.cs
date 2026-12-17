using System.Windows;
using System.Windows.Controls;
using Hearthpulse.Core.Localization;
using Microsoft.Win32;

namespace Hearthpulse.App.Main.SettingsTabs;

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

    private void RaiseReimportClicked(object sender, RoutedEventArgs e) => ReimportClicked?.Invoke(e);

    /// <summary>The window's <c>OnOpenData</c> for this tab's Click.</summary>
    public event Action<RoutedEventArgs>? OpenDataClicked;

    private void RaiseOpenDataClicked(object sender, RoutedEventArgs e) => OpenDataClicked?.Invoke(e);

    /// <summary>The window's save dialog for the settings file.</summary>
    public event Action? ExportSettingsClicked;

    private void RaiseExportSettingsClicked(object sender, RoutedEventArgs e) => ExportSettingsClicked?.Invoke();

    /// <summary>The window's open dialog for a settings file.</summary>
    public event Action? ImportSettingsClicked;

    private void RaiseImportSettingsClicked(object sender, RoutedEventArgs e) => ImportSettingsClicked?.Invoke();

    /// <summary>"Choose folder…" of the 3D replay's asset pack: the folder with <c>current.json</c>.</summary>
    private void OnChooseReplayAssets(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not MainViewModel model)
        {
            return;
        }

        var dialog = new OpenFolderDialog { Title = Loc.T("Settings.Replay3D.ChooseTitle") };
        if (model.Settings.ReplayAssetsDir is { Length: > 0 } chosen)
        {
            dialog.InitialDirectory = chosen;
        }

        if (dialog.ShowDialog(Window.GetWindow(this)) == true)
        {
            model.SetReplayAssetsDir(dialog.FolderName);
        }
    }

    /// <summary>Opening a notice is not a setting: the page's OnSettingChanged must not see it.</summary>
    private void OnDisclosure(object sender, RoutedEventArgs e) => e.Handled = true;
}
