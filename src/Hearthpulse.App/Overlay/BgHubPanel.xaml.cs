using System.Windows.Controls;

namespace Hearthpulse.App.Overlay;

/// <summary>
/// Content of the "bg-hub" overlay panel, the row of buttons at the screen's top right: "Library", "Strategies"
/// (<c>StrategiesHost</c>) and "Timewarped cards" (<c>TimewarpHost</c>), and the open one's panel under them.
/// </summary>
public partial class BgHubPanel : UserControl
{
    public BgHubPanel() => InitializeComponent();
}
