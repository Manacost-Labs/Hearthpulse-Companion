using System.Windows;
using System.Windows.Controls;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main.Pages;
using Hearthpulse.Core;

namespace Hearthpulse.Presentation.Tests;

/// <summary>
/// Home, Battlegrounds and History take the look of the width they are measured at, in that same pass: laid out from
/// SizeChanged, the first frame at a new width was the old look (the baselines' frames on the runner's small screen).
/// </summary>
public sealed class PageWidthLayoutTests
{
    [Fact]
    public void A_page_takes_the_look_of_its_width_in_the_same_layout() => WpfThread.RunFresh(() =>
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(ThemeEngine.Build(ThemePalette.Resolve("Tavern", 0, 0, 1)));
        foreach (var page in new UserControl[] { new OverviewPage(), new BattlegroundsPage(), new HistoryPage() })
        {
            foreach (var (width, narrow, small) in new[] { (790d, true, false), (1010d, false, false), (640d, true, true), (1010d, false, false) })
            {
                page.Measure(new Size(width, 800));
                page.Arrange(new Rect(0, 0, width, 800));
                Assert.Equal((narrow, small), (PageWidth.GetIsNarrow(page), PageWidth.GetIsSmall(page)));
            }
        }
    });
}
