using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core;
using Hearthpulse.Core.Localization;
using System.Windows.Controls;

namespace Hearthpulse.App;

/// <summary>The host's place in Windows: the tray icon with its menu and notifications, and the global hotkeys.</summary>
public partial class App
{
    private const int HotkeyId = 0x484C;
    private const int LayoutHotkeyId = 0x484D;
    private const int RefreshHotkeyId = 0x484E;

    private TrayIcon? _tray;
    private HotkeyWindow? _hotkeys;

    private void SetupTray() => _tray = new TrayIcon(StreamerTrayTip(), () => ShowMain(), TrayMenu);

    /// <summary>The tray menu as of now: built at each opening, so it follows the settings, the language and the theme.</summary>
    private ContextMenu TrayMenu()
    {
        EnsureTheme();
        var menu = new ContextMenu();
        menu.Items.Add(TrayItem("Host.Tray.Open", () => ShowMain()));
        menu.Items.Add(TrayItem("Host.Tray.Overlay", ToggleOverlaySetting, _settings.OverlayEnabled));
        menu.Items.Add(TrayItem("Stream.Tray.Mode", () => _mainViewModel.StreamerMode = !_mainViewModel.StreamerMode, _settings.StreamerMode));
        menu.Items.Add(TrayItem("Host.Tray.Arrange", () => _overlayViewModel.LayoutEditing = !_overlayViewModel.LayoutEditing));
        menu.Items.Add(TrayItem("Host.Tray.HardRefresh", () => HardRefresh("tray menu")));
        menu.Items.Add(TrayItem("Host.Tray.SoftwareRendering", ToggleSoftwareRendering, _settings.OverlaySoftwareRendering));
        menu.Items.Add(new Separator());
        menu.Items.Add(TrayItem("Host.Tray.Quit", () => Quit()));
        return menu;
    }

    /// <summary>One row; every row keeps the check mark's column, so the texts stay in one line.</summary>
    private static MenuItem TrayItem(string text, Action run, bool isChecked = false)
    {
        var check = new TextBlock { Text = isChecked ? "\U000F012C" : string.Empty, FontSize = 16 };
        check.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        var item = new MenuItem { Header = Loc.T(text), Icon = check, IsChecked = isChecked };
        item.Click += (_, _) => run();
        return item;
    }

    private void Notify(string title, string text)
    {
        _tray?.Notify(title, text);
    }

    private void ToggleOverlaySetting()
    {
        _settings.OverlayEnabled = !_settings.OverlayEnabled;
        _main?.SyncOverlaySwitch();
        OnSettingsChanged();
    }

    private void ToggleSoftwareRendering()
    {
        _settings.OverlaySoftwareRendering = !_settings.OverlaySoftwareRendering;
        _settings.Save();
        Notify(Loc.T("Host.Notify.RendererTitle"), _settings.OverlaySoftwareRendering
            ? Loc.T("Host.Notify.SoftwareRendering")
            : Loc.T("Host.Notify.HardwareRendering"));
    }

    private void RegisterHotkey()
    {
        // Not on the main window: a theme change replaces it and the tray lets it go.
        _hotkeys = new HotkeyWindow();
        if (!_hotkeys.Register(HotkeyId, 0x48, () =>
            {
                ShowOverlay();
                _overlay.Suppressed = !_overlay.Suppressed;
                Notify(_overlay.Suppressed ? Loc.T("Host.Notify.OverlayHiddenTitle") : Loc.T("Host.Notify.OverlayShownTitle"),
                    _overlay.Suppressed ? Loc.T("Host.Notify.OverlayHidden") : Loc.T("Host.Notify.OverlayShown"));
            }))
        {
            Diag.Info("Ctrl+Shift+H is taken by another app; overlay hotkey disabled.");
        }

        if (!_hotkeys.Register(LayoutHotkeyId, 0x4C, () => _overlayViewModel.LayoutEditing = !_overlayViewModel.LayoutEditing))
        {
            Diag.Info("Ctrl+Shift+L is taken by another app; layout hotkey disabled.");
        }

        if (!_hotkeys.Register(RefreshHotkeyId, 0x52, () => HardRefresh("Ctrl+Shift+R")))
        {
            Diag.Info("Ctrl+Shift+R is taken by another app; hard refresh hotkey disabled.");
        }
    }
}
