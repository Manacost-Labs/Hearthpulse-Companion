using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Desktop;

internal static partial class OffscreenRenderer
{
    /// <summary>
    /// The Rounds and Replay tabs pointing at each other (<c>history</c> group, after the round fight), at 1000 and 1400 px
    /// wide (or <c>HEARTHPULSE_RENDER_WIDTH</c>) and 840 tall: <c>fightlink-W-rounds.png</c> (a fight with "Show in
    /// replay"), <c>fightlink-W-replay-badge.png</c> (the Replay tab at that fight's combat, its badge by the tabs) and
    /// <c>fightlink-W-rounds-focused.png</c> (the badge clicked: the fight outlined on Rounds). <c>fightlink.txt</c> has
    /// the steps and the badge's text read back from the model.
    /// </summary>
    private static async Task RenderFightLinkAsync(Window main, MainView view, UI.Main.Match.MatchViewModel page, string folder)
    {
        var report = new List<string> { $"theme: {Environment.GetEnvironmentVariable("HEARTHPULSE_THEME") ?? "(saved)"}" };
        var fight = page.Rounds.Select(r => r.Fight).FirstOrDefault(f => f is { CanShowInReplay: true });
        report.Add($"fights: {page.Rounds.Count(r => r.Fight is not null)}, can show in replay: {page.Rounds.Count(r => r.Fight is { CanShowInReplay: true })}");
        var (width, height, minWidth) = (main.Width, main.Height, main.MinWidth);
        try
        {
            if (fight is null)
            {
                report.Add("no fight with a combat in the step-by-step replay");
                return;
            }

            page.Replay3DInline = false;
            main.Height = 840;
            double[] widths = RenderWidth is { } one ? [one] : [1000, 1400];
            foreach (var w in widths)
            {
                main.MinWidth = Math.Min(minWidth, w);
                main.Width = w;
                var tag = $"fightlink-{w:0}";
                page.ShowRounds = true;
                await ShowMatchAsync(main, () => view.GetVisualDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "Fight" && ReferenceEquals(b.DataContext, fight)));
                await Save(main, Path.Combine(folder, tag + "-rounds.png"));

                fight.ShowInReplay.Execute(null);
                await ShowMatchAsync(main, () => view.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "FightBadge"));
                await Save(main, Path.Combine(folder, tag + "-replay-badge.png"));
                report.Add($"{w:0} px: turn {fight.Turn}, step {page.Frame} (fight's {fight.ReplayFrame}), tab {page.Tab}, "
                    + $"badge: {page.ShowFightBadge} \"{page.ReplayFight?.BadgeForecast} В· {page.ReplayFight?.BadgeResult}\"");

                page.OpenFightInRounds.Execute(null);
                await ShowMatchAsync(main, () => null);
                await Save(main, Path.Combine(folder, tag + "-rounds-focused.png"));
                report.Add($"{w:0} px: badge в†’ tab {page.Tab}, outlined: {fight.Focused}");
            }
        }
        finally
        {
            (main.Width, main.Height, main.MinWidth) = (width, height, minWidth);
            foreach (var line in report)
            {
                Console.WriteLine("fightlink: " + line);
            }

            await File.WriteAllLinesAsync(Path.Combine(folder, "fightlink.txt"), report);
        }
    }

    /// <summary>The page laid out, scrolled so the control <paramref name="target"/> finds stands near the top (as it is without one).</summary>
    private static async Task ShowMatchAsync(Window main, Func<Control?> target)
    {
        for (var i = 0; i < 6; i++)
        {
            await Task.Delay(250);
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        main.UpdateLayout();
        if (target() is { IsEffectivelyVisible: true } control && control.FindAncestorOfType<ScrollViewer>() is { } scroller
            && control.TranslatePoint(default, scroller) is { } at)
        {
            scroller.Offset = scroller.Offset.WithY(Math.Max(0, scroller.Offset.Y + at.Y - 24));
            Dispatcher.UIThread.RunJobs();
            main.UpdateLayout();
        }
    }
}
