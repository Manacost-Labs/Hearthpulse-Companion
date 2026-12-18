using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Hearthpulse.App;

public partial class App
{
    /// <summary>
    /// The Rounds and Replay tabs pointing at each other (<c>history</c> group, after the round fight), at 1000 and 1400 px
    /// wide (or <c>HEARTHPULSE_RENDER_WIDTH</c>; the window's minimum is lowered for it): <c>fightlink-W-rounds.png</c>
    /// (a fight with "Show in replay"), <c>fightlink-W-replay-badge.png</c> (the Replay tab at that fight's combat, its
    /// badge by the tabs) and <c>fightlink-W-rounds-focused.png</c> (the badge clicked: the fight outlined on Rounds).
    /// <c>fightlink.txt</c> has the steps and the badge's text read back from the model.
    /// </summary>
    private async Task RenderFightLinkAsync(string folder, Main.Match.MatchViewModel page)
    {
        var report = new List<string> { $"theme: {Environment.GetEnvironmentVariable("HEARTHPULSE_THEME") ?? "(saved)"}" };
        var fight = page.Rounds.Select(r => r.Fight).FirstOrDefault(f => f is { CanShowInReplay: true });
        report.Add($"fights: {page.Rounds.Count(r => r.Fight is not null)}, can show in replay: {page.Rounds.Count(r => r.Fight is { CanShowInReplay: true })}");
        var (width, minWidth) = (_main.Width, _main.MinWidth);
        try
        {
            if (fight is null)
            {
                report.Add("no fight with a combat in the step-by-step replay");
                return;
            }

            page.Replay3DInline = false;
            double[] widths = RenderWidth is { } one ? [one] : [1000, 1400];
            foreach (var w in widths)
            {
                _main.MinWidth = Math.Min(minWidth, w);
                _main.Width = w;
                var tag = $"fightlink-{w:0}";
                page.ShowRounds = true;
                await ShowMatchAsync(Find<Border>(_main, b => b.Name == "Fight" && ReferenceEquals(b.DataContext, fight)));
                Save(_main, Path.Combine(folder, tag + "-rounds.png"));

                fight.ShowInReplay.Execute(null);
                await ShowMatchAsync(Find<Button>(_main, b => b.Name == "FightBadge"));
                Save(_main, Path.Combine(folder, tag + "-replay-badge.png"));
                report.Add($"{w:0} px: turn {fight.Turn}, step {page.Frame} (fight's {fight.ReplayFrame}), tab {page.Tab}, "
                    + $"badge: {page.ShowFightBadge} \"{page.ReplayFight?.BadgeForecast} · {page.ReplayFight?.BadgeResult}\"");

                page.OpenFightInRounds.Execute(null);
                await ShowMatchAsync(null);
                Save(_main, Path.Combine(folder, tag + "-rounds-focused.png"));
                report.Add($"{w:0} px: badge → tab {page.Tab}, outlined: {fight.Focused}");
            }
        }
        finally
        {
            (_main.Width, _main.MinWidth) = (width, minWidth);
            foreach (var line in report)
            {
                Console.WriteLine("fightlink: " + line);
            }

            await File.WriteAllLinesAsync(Path.Combine(folder, "fightlink.txt"), report);
        }
    }

    /// <summary>The match page laid out and drawn, scrolled so <paramref name="target"/> stands near the top (as it is without one).</summary>
    private async Task ShowMatchAsync(FrameworkElement? target)
    {
        _main.ShowPage("History");
        await Task.Delay(1500);
        _main.UpdateLayout();
        if (target is { IsVisible: true } && _main.FindName("PageMatch") is ScrollViewer scroller)
        {
            scroller.ScrollToVerticalOffset(Math.Max(0, scroller.VerticalOffset + target.TranslatePoint(default, scroller).Y - 24));
            await Task.Delay(600);
            _main.UpdateLayout();
        }
    }

    private static T? Find<T>(DependencyObject root, Func<T, bool> match) where T : FrameworkElement
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T element && match(element))
            {
                return element;
            }

            if (Find(child, match) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}
