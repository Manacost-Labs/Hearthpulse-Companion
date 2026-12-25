using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.App.Main;
using Hearthpulse.App.Main.Home;
using Hearthpulse.App.Main.Pages;
using Hearthpulse.Core;
using Hearthpulse.Core.Api;
using Hearthpulse.Core.Data;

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

    /// <summary>
    /// The light ends where the stage does in the very layout that changed the stage, not one later: the baselines' frames
    /// had it cut through the hero (CI run 51812492747). A frame lays the tree out itself, where SizeChanged is not raised;
    /// a window raises it, and one layout, so one frame, is enough there too.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_light_reaches_the_stages_bottom_in_the_same_layout(bool window) => WpfThread.RunFresh(() =>
    {
        var app = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(ThemeEngine.Build(ThemePalette.Resolve("Tavern", 0, 0, 1)));
        var model = new MainViewModel(HistoryStore.InMemory(), new AppSettings(), TestApp.Data) { Background = BackgroundWork.Inline };
        var shown = new HomeStage("k", "2", IsPlace: true, "Win", "HERO_01", "Garrosh", "caption", string.Empty, string.Empty, 0,
            new HomeTable([], [new StripCard("CS2_231", "0", "Wisp")], string.Empty, string.Empty), Replay: null);
        foreach (var stage in new[] { model.HomeBoard, model.BgBoard, model.CtBoard, model.ArenaBoard })
        {
            stage.Show(shown, record: null);
        }

        // Its rules wrap on a narrow page, so the stage grows with them.
        model.SetBrawlArticles(new BrawlArticles(new ManacostArticle("Title", string.Join(' ', Enumerable.Repeat("rules", 60)), DateTime.UnixEpoch, new Uri("https://hs-manacost.ru/a/"), null), null));
        foreach (var page in new UserControl[] { new OverviewPage(), new BattlegroundsPage(), new ConstructedPageView(), new ArenaPageView(), new BrawlPageView() })
        {
            page.DataContext = model;
            using var source = window ? new HwndSource(new HwndSourceParameters("light") { WindowStyle = 0 }) { RootVisual = page } : null;
            page.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
            var light = (FrameworkElement)page.FindName("StageLight");
            var head = (FrameworkElement)(page.FindName("Head") ?? page.FindName("Stage"));
            var heights = new HashSet<double>();
            foreach (var width in new[] { 1010d, 640d, 790d, 1010d })
            {
                if (window)
                {
                    page.Width = width;
                    page.Height = 800;
                    page.UpdateLayout();
                }
                else
                {
                    page.Measure(new Size(width, 800));
                    page.Arrange(new Rect(0, 0, width, 800));
                }

                var bottom = head.TransformToAncestor(page).Transform(new Point(0, head.ActualHeight)).Y;
                Assert.Equal(bottom, light.ActualHeight, 3);
                heights.Add(bottom);
            }

            Assert.True(heights.Count > 1, $"{page.GetType().Name}: the stage is as high at every width, the test shows nothing");
        }
    });
}
