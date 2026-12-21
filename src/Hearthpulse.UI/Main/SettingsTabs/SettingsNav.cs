using Avalonia;
using Avalonia.Controls;

namespace Hearthpulse.UI.Main.SettingsTabs;

/// <summary>
/// What a Settings section button shows besides its name (RadioButton.settingsNav, SettingsStyles.axaml): an MDI glyph
/// and one line on what is inside. As tiles over a narrow page (the list's class <c>tiles</c>) the line is left out.
/// </summary>
public static class SettingsNav
{
    public static readonly AttachedProperty<string> GlyphProperty =
        AvaloniaProperty.RegisterAttached<Control, string>("Glyph", typeof(SettingsNav), string.Empty);

    public static readonly AttachedProperty<string> NoteProperty =
        AvaloniaProperty.RegisterAttached<Control, string>("Note", typeof(SettingsNav), string.Empty);

    public static string GetGlyph(Control control) => control.GetValue(GlyphProperty);

    public static void SetGlyph(Control control, string value) => control.SetValue(GlyphProperty, value);

    public static string GetNote(Control control) => control.GetValue(NoteProperty);

    public static void SetNote(Control control, string value) => control.SetValue(NoteProperty, value);
}
