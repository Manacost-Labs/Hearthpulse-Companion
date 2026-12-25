using System.IO;
using Hearthpulse.Core.Tracking;

namespace Hearthpulse.App;

/// <summary><c>--render-ui</c>: the Constructed panels under hostile data (<see cref="ConstructedStressScene"/>).</summary>
public partial class App
{
    /// <summary>
    /// <c>overlay-constructed-stress</c> at the data copy's overlay scale, then at 0.6 and 1.6 (<c>-s06</c>, <c>-s16</c>), then on a 4:3 screen (<c>-4x3</c>);
    /// the settings are put back. Skipped without a card database.
    /// </summary>
    private async Task RenderConstructedStressAsync(string folder)
    {
        if (ConstructedStressScene.Build(_cards) is not { } view)
        {
            Console.WriteLine("overlay-constructed-stress: no card database, skipped");
            return;
        }

        var snapshot = LiveSnapshot.Empty with { Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED", Constructed = view };
        var scale = _settings.OverlayScale;
        try
        {
            foreach (var (size, width, tag) in new[] { (scale, 1920, string.Empty), (0.6, 1920, "-s06"), (1.6, 1920, "-s16"), (scale, 1440, "-4x3") })
            {
                _settings.OverlayScale = size;
                _overlayViewModel.Update(snapshot, _cards, _settings, null);
                await _overlay.RenderToFileAsync(Path.Combine(folder, "overlay-constructed-stress" + tag + ".png"), width, 1080, 0);
            }
        }
        finally
        {
            _settings.OverlayScale = scale;
            _overlayViewModel.Update(snapshot, _cards, _settings, null);
        }
    }
}
