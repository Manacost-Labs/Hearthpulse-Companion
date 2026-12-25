using System.Windows;

namespace Hearthpulse.App.Main.Home;

/// <summary>The height of the light under a page's stage (StageFill): from the window's top edge to the stage's bottom.</summary>
internal static class StageLighting
{
    /// <summary>The top bar's part of a page, which only the light fills; the first row of the page's grid.</summary>
    public const double TopBar = 52;

    /// <summary>
    /// Takes the height of a stage measured just now. The page calls it as it is measured: SizeChanged comes after the
    /// layout, so at a new width the light would end where the old stage did until the next one.
    /// </summary>
    /// <returns>True when the light changed, and the page has to be measured with it.</returns>
    public static bool Reach(FrameworkElement light, UIElement stage)
    {
        var height = TopBar + stage.DesiredSize.Height;
        if (light.Height.Equals(height))
        {
            return false;
        }

        light.Height = height;
        return true;
    }
}
