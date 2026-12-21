using System.Windows;

namespace Hearthpulse.App.Main.SettingsTabs;

/// <summary>
/// What a Settings section button shows besides its name (the SettingsNavItem style, SettingsPage.xaml): an MDI glyph
/// and one line on what is inside. <see cref="CompactProperty"/> is set on the list when it lays the sections out as
/// tiles over a narrow page; the line is left out then.
/// </summary>
public static class SettingsNav
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.RegisterAttached(
        "Glyph", typeof(string), typeof(SettingsNav), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty NoteProperty = DependencyProperty.RegisterAttached(
        "Note", typeof(string), typeof(SettingsNav), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty CompactProperty = DependencyProperty.RegisterAttached(
        "Compact", typeof(bool), typeof(SettingsNav), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));

    public static string GetGlyph(DependencyObject d) => (string)d.GetValue(GlyphProperty);

    public static void SetGlyph(DependencyObject d, string value) => d.SetValue(GlyphProperty, value);

    public static string GetNote(DependencyObject d) => (string)d.GetValue(NoteProperty);

    public static void SetNote(DependencyObject d, string value) => d.SetValue(NoteProperty, value);

    public static bool GetCompact(DependencyObject d) => (bool)d.GetValue(CompactProperty);

    public static void SetCompact(DependencyObject d, bool value) => d.SetValue(CompactProperty, value);
}
