using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Hearthpulse.Core.Battlegrounds;
using Hearthpulse.Core.Replay;
using A = Hearthpulse.UI.Main.Match;
using AHome = Hearthpulse.UI.Main.Home;
using W = Hearthpulse.App.Main.Match;
using WHome = Hearthpulse.App.Main.Home;
using AvaToken = Hearthpulse.UI.Overlay.MinionToken;
using WpfToken = Hearthpulse.App.Overlay.MinionToken;

namespace Hearthpulse.Presentation.Tests;

/// <summary>Exercise the actual History list with a different portrait in every slot, including a jump over 290 boards.</summary>
[Collection(nameof(TokenPortraitCacheTests))]
public sealed class HistoryTokenScrollTests
{
    private const int Games = 300;

    private static string Id(int game, int slot) => $"HISTORY_{game}_{slot}";

    [Fact]
    public void Wpf_only_requests_portraits_for_visible_games() => WpfThread.RunFresh(() =>
    {
        var view = new W.ReplayLibraryView();
        var list = view.List;
        list.ItemsSource = Enumerable.Range(0, Games).Select(i =>
        {
            var card = new W.LibraryCard(ReplayShelf.Recent, null, null, true) { Title = $"Game {i}" };
            card.SetTable(() => new WHome.HomeTable([.. Enumerable.Range(0, 7).Select(j => new WHome.StripMinion(new MinionFace(Id(i, j), 3, 2, false), ""))], [], "", ""));
            return card;
        }).ToList();
        var window = new Window
        {
            Content = view, Width = 930, Height = 580, Left = -20000, Top = -20000, ShowActivated = false,
            WindowStyle = WindowStyle.None, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
        };
        var requested = new HashSet<string>();
        var arrival = WpfToken.ArtArrival;
        WpfToken.ArtArrival = id =>
        {
            requested.Add(id);
            return Task.FromResult<ImageSource?>(null);
        };
        try
        {
            window.Show();
            Pump();
            var scroll = Child<ScrollViewer>(list)!;
            void Check(int expected)
            {
                var visible = new List<int>();
                var realized = 0;
                for (var i = 0; i < Games; i++)
                {
                    if (list.ItemContainerGenerator.ContainerFromIndex(i) is not ListBoxItem row)
                    {
                        continue;
                    }

                    realized++;
                    var y = row.TranslatePoint(default, scroll).Y;
                    if (y < scroll.ViewportHeight && y + row.ActualHeight > 0)
                    {
                        visible.Add(i);
                    }
                }

                CheckViewport(expected, realized, visible, requested);
            }

            Check(0);
            requested.Clear();
            scroll.ScrollToEnd();
            Pump();
            Check(Games - 1);
            Assert.Null(list.ItemContainerGenerator.ContainerFromIndex(0));
        }
        finally
        {
            WpfToken.ArtArrival = arrival;
            window.Close();
        }
    });

    [Fact]
    public void Avalonia_only_requests_portraits_for_visible_games() => AvaloniaSkia.Run(() =>
    {
        var view = new A.ReplayLibraryView();
        var list = Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.ListBox>(view, "List")!;
        list.ItemsSource = Enumerable.Range(0, Games).Select(i =>
        {
            var card = new A.LibraryCard(ReplayShelf.Recent, null, null, true) { Title = $"Game {i}" };
            card.SetTable(() => new AHome.HomeTable([.. Enumerable.Range(0, 7).Select(j => new AHome.StripMinion(new MinionFace(Id(i, j), 3, 2, false), ""))], [], "", ""));
            return card;
        }).ToList();
        var window = new Avalonia.Controls.Window { Width = 930, Height = 580, Content = view };
        var requested = new HashSet<string>();
        var arrival = AvaToken.ArtArrival;
        AvaToken.ArtArrival = id =>
        {
            requested.Add(id);
            return Task.FromResult<Avalonia.Media.Imaging.Bitmap?>(null);
        };
        try
        {
            window.Show();
            Frame();
            var scroll = list.GetVisualDescendants().OfType<Avalonia.Controls.ScrollViewer>().First();
            void Check(int expected)
            {
                var rows = list.GetRealizedContainers().ToList();
                var visible = rows.Where(row =>
                {
                    var y = Avalonia.VisualExtensions.TranslatePoint(row, default, scroll)!.Value.Y;
                    return y < scroll.Viewport.Height && y + row.Bounds.Height > 0;
                }).Select(list.IndexFromContainer).ToList();
                CheckViewport(expected, rows.Count, visible, requested);
            }

            Check(0);
            requested.Clear();
            scroll.ScrollToEnd();
            Frame();
            Check(Games - 1);
            Assert.Null(list.ContainerFromIndex(0));
        }
        finally
        {
            AvaToken.ArtArrival = arrival;
            window.Close();
        }
    });

    private static void CheckViewport(int expected, int realized, List<int> visible, HashSet<string> requested)
    {
        Assert.InRange(realized, 1, 10);
        Assert.Contains(expected, visible);
        var allowed = visible.SelectMany(i => Enumerable.Range(0, 7).Select(j => Id(i, j))).ToHashSet();
        Assert.True(requested.IsSubsetOf(allowed),
            $"Visible games {string.Join(", ", visible)}. Offscreen portraits {string.Join(", ", requested.Except(allowed))}");
        for (var j = 0; j < 7; j++)
        {
            Assert.Contains(Id(expected, j), requested);
        }
    }

    private static T? Child<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if ((child as T ?? Child<T>(child)) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        _ = Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static void Frame()
    {
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }
}
