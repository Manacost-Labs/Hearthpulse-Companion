using Avalonia.Headless;
using Hearthpulse.App.Infrastructure;
using Hearthpulse.Core.Battlegrounds;
using A = Hearthpulse.UI.Main.Home;
using AvaMotion = Hearthpulse.UI.Infrastructure.Motion;
using AvaStrip = Hearthpulse.UI.Overlay.BoardStrip;
using W = Hearthpulse.App.Main.Home;
using WpfStrip = Hearthpulse.App.Overlay.BoardStrip;

namespace Hearthpulse.Presentation.Tests;

/// <summary>A token stands above its row while its card is open, only with motion on, and asks for no frame at rest.</summary>
[Collection(MotionCollection.Name)]
public sealed class StripLiftTests
{
    private static readonly MinionFace[] Faces = [.. Enumerable.Range(1, 3).Select(i => new MinionFace("BG21_00" + i, 3, 4, false))];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_wpf_token_rises_under_the_pointer_unless_motion_is_off(bool reduced) => WpfThread.RunFresh(() =>
    {
        var saved = Motion.Reduced;
        try
        {
            Motion.Reduced = reduced;
            var strip = new WpfStrip { Minions = [.. Faces.Select(f => new W.StripMinion(f, "Minion"))] };
            strip.Hover(1);
            Assert.Equal(Motion.On ? 1 : -1, strip.Lifted);
            strip.Hover(2);
            Assert.Equal(Motion.On ? 2 : -1, strip.Lifted);
            strip.Minions = [new(Faces[0], "Minion")];
            Assert.Equal(-1, strip.Lifted);
        }
        finally
        {
            Motion.Reduced = saved;
        }
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_avalonia_token_rises_and_comes_back_and_then_no_frame_is_asked_for(bool reduced) => AvaloniaSkia.Run(() =>
    {
        var saved = AvaMotion.Reduced;
        var strip = new AvaStrip { Minions = [.. Faces.Select(f => new A.StripMinion(f, "Minion"))] };
        var window = new Avalonia.Controls.Window { Width = 600, Height = 200, Content = strip };
        try
        {
            AvaMotion.Reduced = reduced;
            window.Show();
            strip.Hover(1);
            Assert.Equal(AvaMotion.On, strip.Lifting);
            RunFrames(strip);
            Assert.Equal(AvaMotion.On ? 4 : 0, strip.HeightOf(1));
            strip.Hover(-1);
            RunFrames(strip);
            Assert.Equal((-1, 0d), (strip.Lifted, strip.HeightOf(1)));
        }
        finally
        {
            AvaMotion.Reduced = saved;
            window.Close();
        }
    });

    private static void RunFrames(AvaStrip strip)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        do
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
        while (strip.Lifting && watch.Elapsed < TimeSpan.FromSeconds(10));
        Assert.False(strip.Lifting);
    }
}
