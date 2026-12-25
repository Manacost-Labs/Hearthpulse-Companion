using System.IO;
using System.Windows;
using Hearthpulse.App.Controls;
using Hearthpulse.App.Overlay;
using Hearthpulse.Core;
using Hearthpulse.Core.Arena;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary><c>--render-ui</c>: the card lists in every look (<see cref="DeckLooksScene"/>).</summary>
public partial class App
{
    /// <summary>
    /// <c>HEARTHPULSE_RENDER_ONLY=decklooks</c>: for each look <c>deck-&lt;look&gt;</c>, <c>-4x3</c>, the longest names on
    /// 4:3 at a larger overlay (<c>-4x3-s14</c>), a row under the mouse (<c>-hover</c>), the Arena picks (<c>-arena</c>), and
    /// with the capsules a Secret under the mouse (<c>-secret</c>). The settings are put back.
    /// </summary>
    private async Task RenderDeckLooksAsync(string folder)
    {
        await LoadArenaMetaAsync();
        var (scale, style, arena) = (_settings.OverlayScale, _settings.DeckStyle, _settings.ShowArenaDraft);
        var game = LiveSnapshot.Empty with
        {
            Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED", Constructed = DeckLooksScene.Build(_cards, "Жрец на контроле"),
        };
        try
        {
            foreach (var look in Enum.GetValues<DeckStyle>())
            {
                var name = "deck-" + look.ToString().ToLowerInvariant();
                _settings.DeckStyle = look;
                await Frame(game, scale, name, 1920);
                await Frame(game, scale, name + "-4x3", 1440);
                await Frame(game with { Constructed = ConstructedStressScene.Build(_cards) }, 1.4, name + "-4x3-s14", 1440);
                await Hover(name + "-hover", e => e is CardRow { Row.CardId: "SCH_517" });
                if (look == DeckStyle.Capsules)
                {
                    await Hover(name + "-secret", e => e.DataContext is SecretTile);
                }

                _settings.ShowArenaDraft = true;
                await Frame(LiveSnapshot.Empty with { Scene = "DRAFT", HearthstoneRunning = true, ArenaDraft = ArenaDraftScene.CardPick(_arenaMeta ?? ArenaMeta.Empty, _cards) },
                    scale, name + "-arena", 1920);
                _settings.ShowArenaDraft = arena;
            }
        }
        finally
        {
            (_settings.OverlayScale, _settings.DeckStyle, _settings.ShowArenaDraft) = (scale, style, arena);
            _overlayViewModel.Update(LiveSnapshot.Empty, _cards, _settings, null);
        }

        async Task Frame(LiveSnapshot snapshot, double size, string name, int width)
        {
            _settings.OverlayScale = size;
            _overlayViewModel.Update(snapshot, _cards, _settings, null);
            await _overlay.RenderToFileAsync(Path.Combine(folder, name + ".png"), width, 1080, 0);
        }

        async Task Hover(string name, Predicate<FrameworkElement> under)
        {
            _settings.OverlayScale = scale;
            _overlayViewModel.Update(game, _cards, _settings, null);
            _overlay.LayOutFor(1920, 1080);
            _overlay.UpdateLayout();
            CardRow? row = null;
            if (_overlay.PreviewHost.ShowFirst(_overlay, e => under(e) && ((row = e as CardRow) is null || (row.Lit = true))))
            {
                await _overlay.RenderToFileAsync(Path.Combine(folder, name + ".png"), 1920, 1080, 0);
            }

            _overlay.PreviewHost.Hide();
            if (row is not null)
            {
                row.Lit = false;
            }
        }
    }
}
