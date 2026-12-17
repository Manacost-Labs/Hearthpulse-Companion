using Avalonia;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace Hearthpulse.UI;

/// <summary>Theme and fonts shared by every Hearthpulse shell; platform shells derive from it.</summary>
public class HearthpulseApp : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);

        // Windows keeps its native UI font; everywhere else the bundled Inter gives the same look on every system, and so
        // does an isolated run (visual baselines) on Windows too.
        // Graphite titles and numbers use the UI family too (the theme's Montserrat stays for a host without Inter, as tests).
        if (OperatingSystem.IsWindows() && !Hearthpulse.Core.Isolation.On)
        {
            Resources["UiFont"] = new FontFamily("Segoe UI Variable Text, Segoe UI");
            Resources["DisplayFont"] = new FontFamily("Segoe UI Variable Display, Segoe UI");
        }
        else
        {
            Resources["DisplayFont"] = new FontFamily("fonts:Inter#Inter");
        }
    }
}
