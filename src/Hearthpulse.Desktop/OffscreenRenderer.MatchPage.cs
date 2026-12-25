using Avalonia.Controls;
using Hearthpulse.UI;
using Hearthpulse.UI.Main;

namespace Hearthpulse.Desktop;

/// <summary>
/// <c>matchpage</c>: the match page as the window shows it, at <c>HEARTHPULSE_RENDER_WIDTH</c> and
/// <c>HEARTHPULSE_RENDER_HEIGHT</c>. Same scenes as the WPF DevRender.
/// </summary>
internal static partial class OffscreenRenderer
{
    private static async Task RenderMatchWindowAsync(Window main, MainView view, AppHost host, string folder)
    {
        main.Width = RenderWidth ?? main.Width;
        main.Height = RenderHeight ?? main.Height;
        var page = host.Main.MatchPage;
        var games = host.History.Recent(400);
        foreach (var game in games.Where(g => g.Replay is not null && !g.IsBattlegrounds))
        {
            if (!await OpenAsync(game.Key) || page.FrameMax == 0)
            {
                continue;
            }

            page.Frame = page.FrameMax * 2 / 3;
            await SaveAsync("main-match-page-ct");
            page.ShowDecks = true;
            await SaveAsync("main-match-page-ct-decks");
            page.ShowAnalysis = true;
            await SaveAsync("main-match-page-ct-analysis");
            page.ShowReplay = true;
            break;
        }

        if (games.FirstOrDefault(g => g.Replay is not null && g.IsBattlegrounds) is { } battlegrounds && await OpenAsync(battlegrounds.Key))
        {
            await SaveAsync("main-match-page-bg-heroes");
            foreach (var (name, frame) in BgStepScenes(page).Where(s => s.Frame >= 0))
            {
                page.Frame = frame;
                await SaveAsync(name.Replace("match-bg", "match-page-bg", StringComparison.Ordinal));
            }

            page.ShowRounds = true;
            await SaveAsync("main-match-page-bg-rounds");
            page.ShowLobby = true;
            await SaveAsync("main-match-page-bg-lobby");
        }

        if (games.FirstOrDefault(g => g.Replay is null) is { } bare && await OpenAsync(bare.Key))
        {
            await SaveAsync("main-match-page-nofile");
        }

        page.Back.Execute(null);

        async Task<bool> OpenAsync(string key)
        {
            var opened = await host.Main.OpenMatchPageAsync(key);
            view.ShowPage("History");
            return opened;
        }

        async Task SaveAsync(string name)
        {
            await Save(main, Path.Combine(folder, name + ".png"));
        }
    }
}
