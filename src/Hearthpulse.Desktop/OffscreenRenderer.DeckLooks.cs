using Avalonia.Controls;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Desktop;

/// <summary><c>--render-ui</c>: the card lists in every look (<see cref="DeckLooksScene"/>).</summary>
internal static partial class OffscreenRenderer
{
    /// <summary>
    /// <c>HEARTHPULSE_RENDER_ONLY=decklooks</c>: for each look <c>deck-&lt;look&gt;</c>, <c>-4x3</c>, the longest names on
    /// 4:3 at a larger overlay (<c>-4x3-s14</c>), a row under the mouse (<c>-hover</c>), the Arena picks (<c>-arena</c>), and
    /// with the capsules a Secret under the mouse (<c>-secret</c>). The settings are put back.
    /// </summary>
    private static async Task RenderDeckLooksAsync(AppHost host, AppSettings settings, string folder)
    {
        await host.LoadArenaMetaAsync();
        var (overlay, overlayView) = OpenOverlay(host, settings);
        var (scale, style, arena) = (settings.OverlayScale, settings.DeckStyle, settings.ShowArenaDraft);
        var game = LiveSnapshot.Empty with
        {
            Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED", Constructed = DeckLooksScene.Build(host.Cards, "Жрец на контроле"),
        };
        try
        {
            foreach (var look in Enum.GetValues<DeckStyle>())
            {
                var name = "deck-" + look.ToString().ToLowerInvariant();
                settings.DeckStyle = look;
                await Frame(game, scale, name, 1920);
                await Frame(game with { Constructed = ConstructedStressScene.Build(host.Cards) }, 1.4, name + "-4x3-s14", 1440);
                await Frame(game, scale, name + "-4x3", 1440);
                await Hover(name + "-hover", e => e is CardRow { Row.CardId: "SCH_517" });
                if (look == DeckStyle.Capsules)
                {
                    await Hover(name + "-secret", e => e.DataContext is SecretTile);
                }

                settings.ShowArenaDraft = true;
                await Frame(LiveSnapshot.Empty with { Scene = "DRAFT", HearthstoneRunning = true, ArenaDraft = ArenaDraftScene.CardPick(host.ArenaMeta ?? ArenaMeta.Empty, host.Cards) },
                    scale, name + "-arena", 1920);
                settings.ShowArenaDraft = arena;
            }
        }
        finally
        {
            (settings.OverlayScale, settings.DeckStyle, settings.ShowArenaDraft) = (scale, style, arena);
            host.Overlay.Update(LiveSnapshot.Empty, host.Cards, settings, null);
            overlay.Close();
        }

        async Task Frame(LiveSnapshot snapshot, double size, string name, int width)
        {
            settings.OverlayScale = size;
            host.Overlay.Update(snapshot, host.Cards, settings, null);
            overlay.Width = width;
            overlayView.Fit(width, 1080);
            await Save(overlay, Path.Combine(folder, name + ".png"));
        }

        async Task Hover(string name, Func<Control, bool> under)
        {
            settings.OverlayScale = scale;
            host.Overlay.Update(game, host.Cards, settings, null);
            overlay.Width = 1920;
            overlayView.Fit(1920, 1080);

            // Coming from 4:3 the rows leave the place of End Turn a pass later: the card opens beside the row where it comes to rest
            await Task.Delay(250);
            Dispatcher.UIThread.RunJobs();
            CardRow? row = null;
            if (overlayView.ShowPreviewFor(e => under(e) && ((row = e as CardRow) is null || (row.Lit = true))))
            {
                await Save(overlay, Path.Combine(folder, name + ".png"));
            }

            overlayView.HidePreview();
            if (row is not null)
            {
                row.Lit = false;
            }
        }
    }
}
