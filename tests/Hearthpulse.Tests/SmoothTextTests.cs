using System.Xml.Linq;

namespace Hearthpulse.Tests;

/// <summary>
/// WPF text is laid out in Ideal formatting in every window, the overlay included (owner, 2026-12-21): Display fitted
/// Manrope and Rubik to whole pixels, which read as unsmoothed text and broke the letters under the overlay's scale.
/// Read from the markup of the WPF app; Avalonia has no such mode.
/// </summary>
public sealed class SmoothTextTests
{
    private const string Mode = "TextOptions.TextFormattingMode";

    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string App = Path.Combine(RepoFiles.Root, "src", "Hearthpulse.App") + Path.DirectorySeparatorChar;

    [Fact]
    public void The_window_style_names_ideal_formatting()
    {
        var theme = XDocument.Load(Path.Combine(App, "Themes", "Theme.xaml"));
        var window = theme.Descendants().Single(e => e.Name.LocalName == "Style" && (string?)e.Attribute(Xaml + "Key") == "AppWindow");
        var setter = window.Elements().Single(e => (string?)e.Attribute("Property") == Mode);
        Assert.Equal("Ideal", (string?)setter.Attribute("Value"));
    }

    /// <summary>The one text left in Display: the BETA flag's 8 px capitals, which blur when smoothed.</summary>
    [Fact]
    public void Only_the_beta_flag_is_laid_out_in_display_formatting()
    {
        var display = Sources(".xaml").SelectMany(path => XDocument.Load(path).Descendants()
            .Where(e => (string?)e.Attribute(Mode) == "Display"
                        || ((string?)e.Attribute("Property") == Mode && (string?)e.Attribute("Value") == "Display"))
            .Select(e => $"{Path.GetFileName(path)}: {(string?)e.Attribute("Text") ?? e.Name.LocalName}"));
        Assert.Equal(["MainWindow.xaml: {i:Loc Main.Beta}"], display);

        // Trees built in code (render sheets, dialogs) take the default, which is Ideal.
        Assert.DoesNotContain(Sources(".cs"), path => File.ReadAllText(path).Contains("TextFormattingMode.Display", StringComparison.Ordinal));
    }

    private static IEnumerable<string> Sources(string extension) =>
        RepoFiles.Sources(extension).Where(path => path.StartsWith(App, StringComparison.Ordinal));
}
