using Avalonia;
using Avalonia.Markup.Xaml;

namespace Hearthpulse.UI;

/// <summary>Theme and fonts shared by every Hearthpulse shell; platform shells derive from it.</summary>
public class HearthpulseApp : Application
{
    public override void Initialize()
    {
        // Graphite's type is bundled (the theme's UiFont Manrope and DisplayFont Rubik): the same look on every system.
        AvaloniaXamlLoader.Load(this);
    }
}
