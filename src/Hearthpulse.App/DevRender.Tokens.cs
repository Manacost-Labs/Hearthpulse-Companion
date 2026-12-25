using System.IO;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary><c>--render-ui</c>: the panels that are a token with details under it (<see cref="TokenPanelsScene"/>).</summary>
public partial class App
{
    /// <summary><c>HEARTHPULSE_RENDER_ONLY=tokens</c>: the frames of <see cref="TokenPanelsScene"/>, then <c>tokens-toast</c>. The settings are put back.</summary>
    private async Task RenderTokensAsync(string folder)
    {
        await LoadArenaMetaAsync();
        var (scale, style, open) = (_settings.OverlayScale, _settings.DeckStyle, _settings.OpenDetails);
        var (arena, graveyard, likely, timer) = (_settings.ShowArenaDraft, _settings.ShowGraveyard, _settings.ShowLikelyDeck, _settings.ShowTurnTimer);
        try
        {
            (_settings.ShowArenaDraft, _settings.ShowGraveyard, _settings.ShowLikelyDeck, _settings.ShowTurnTimer) = (true, true, true, true);
            foreach (var frame in TokenPanelsScene.Frames(_cards, _constructedLoader.Default, _arenaMeta ?? ArenaMeta.Empty, DateTime.Now))
            {
                (_settings.OverlayScale, _settings.DeckStyle, _settings.OpenDetails) = (frame.Scale, frame.Style, [.. frame.Open]);
                _overlayViewModel.Update(frame.Snapshot, _cards, _settings, null);
                await _overlay.RenderToFileAsync(Path.Combine(folder, frame.Name + ".png"), frame.Width, 1080, 0);
            }

            _settings.OverlayScale = scale;
            _overlayViewModel.Update(LiveSnapshot.Empty with { HearthstoneRunning = true }, _cards, _settings, null);
            _overlayViewModel.ShowOutcome(new GameOutcome("BATTLEGROUNDS", "Win", 2, 6480, 6554, "TB_BaconShop_HERO_16"));
            await _overlay.RenderToFileAsync(Path.Combine(folder, "tokens-toast.png"), 1920, 1080, 0);
            _overlayViewModel.ShowToast = false;
        }
        finally
        {
            (_settings.OverlayScale, _settings.DeckStyle, _settings.OpenDetails) = (scale, style, open);
            (_settings.ShowArenaDraft, _settings.ShowGraveyard, _settings.ShowLikelyDeck, _settings.ShowTurnTimer) = (arena, graveyard, likely, timer);
            _overlayViewModel.Update(LiveSnapshot.Empty, _cards, _settings, null);
        }
    }
}
