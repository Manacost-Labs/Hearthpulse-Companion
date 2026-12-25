using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI;

namespace Hearthpulse.Desktop;

/// <summary><c>--render-ui</c>: the panels that are a token with details under it (<see cref="TokenPanelsScene"/>).</summary>
internal static partial class OffscreenRenderer
{
    /// <summary><c>HEARTHPULSE_RENDER_ONLY=tokens</c>: the frames of <see cref="TokenPanelsScene"/>, then <c>tokens-toast</c>. The settings are put back.</summary>
    private static async Task RenderTokensAsync(AppHost host, AppSettings settings, string folder)
    {
        await host.LoadArenaMetaAsync();
        var (overlay, overlayView) = OpenOverlay(host, settings);
        var (scale, style, open) = (settings.OverlayScale, settings.DeckStyle, settings.OpenDetails);
        var (arena, graveyard, likely, timer) = (settings.ShowArenaDraft, settings.ShowGraveyard, settings.ShowLikelyDeck, settings.ShowTurnTimer);
        try
        {
            (settings.ShowArenaDraft, settings.ShowGraveyard, settings.ShowLikelyDeck, settings.ShowTurnTimer) = (true, true, true, true);
            foreach (var frame in TokenPanelsScene.Frames(host.Cards, host.ConstructedMeta, host.ArenaMeta ?? ArenaMeta.Empty))
            {
                (settings.OverlayScale, settings.DeckStyle, settings.OpenDetails) = (frame.Scale, frame.Style, [.. frame.Open]);
                host.Overlay.Update(frame.Snapshot(DateTime.Now), host.Cards, settings, null);
                overlay.Width = frame.Width;
                overlayView.Fit(frame.Width, 1080);
                await Save(overlay, Path.Combine(folder, frame.Name + ".png"));
            }

            settings.OverlayScale = scale;
            host.Overlay.Update(LiveSnapshot.Empty with { HearthstoneRunning = true }, host.Cards, settings, null);
            host.Overlay.ShowOutcome(new GameOutcome("BATTLEGROUNDS", "Win", 2, 6480, 6554, "TB_BaconShop_HERO_16"));
            overlay.Width = 1920;
            overlayView.Fit(1920, 1080);
            await Save(overlay, Path.Combine(folder, "tokens-toast.png"));
            host.Overlay.ShowToast = false;
        }
        finally
        {
            (settings.OverlayScale, settings.DeckStyle, settings.OpenDetails) = (scale, style, open);
            (settings.ShowArenaDraft, settings.ShowGraveyard, settings.ShowLikelyDeck, settings.ShowTurnTimer) = (arena, graveyard, likely, timer);
            host.Overlay.Update(LiveSnapshot.Empty, host.Cards, settings, null);
            overlay.Close();
        }
    }
}
