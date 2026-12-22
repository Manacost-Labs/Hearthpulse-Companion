using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Localization;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

public sealed partial class LocBindingTests
{
    /// <summary>
    /// The Avalonia medals of a choice and of the mulligan at three overlay scales: each over its own card and the
    /// choice's leaving every click to the game, the mulligan's taking a click only on the medal itself.
    /// </summary>
    [Fact]
    public void Avalonia_medals_stand_over_the_cards_they_grade() => Headless.Run(() =>
    {
        var app = Application.Current!;
        var theme = Theme();
        Loc.Instance.SetLanguage(Loc.English);
        try
        {
            foreach (var scale in new[] { 0.7, 1.0, 1.6 })
            {
                foreach (var count in new[] { 2, 3, 4 })
                {
                    ChoiceMedals(scale, count);
                }

                MulliganMedals(scale);
            }
        }
        finally
        {
            app.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    });

    private static void ChoiceMedals(double scale, int count)
    {
        var (window, overlay) = PickOverlay(scale, new BattlegroundsView(6, 3, 6, "HERO_ME", 30, 0, 1, false, false, false, [], ["DEMON", "BEAST", "MURLOC", "QUILBOAR", "ELEMENTAL"], true,
            [], [], [], [], null, 0, [], [])
        {
            DiscoverOptions = [.. Enumerable.Range(0, count).Select(i => new BgDiscoverOption($"BG_D_{i}", $"Option {i}", 3, null))],
            DiscoverAdvice = [.. Enumerable.Range(0, count).Select(i => new ShopPick($"BG_D_{i}", $"Option {i}", 3, 50, string.Empty, i == 0, i) { Placement = 3.6 + (i * 0.3) })],
        });
        try
        {
            var medals = PickCards(overlay, "choice-row").ConvertAll(m => OnScreen(m, overlay));
            var expected = PickRowLayout.Choices.OnScreen(count, 1920, 1080, scale);
            Assert.Equal(count, medals.Count);
            for (var i = 0; i < count; i++)
            {
                Assert.True(Math.Abs(medals[i].Center.X - expected[i].Centre) <= 1.5, $"scale {scale}, {count}: medal {i} at {medals[i]}");
                Assert.InRange(medals[i].Top, 221, 224);
                Assert.False(overlay.IsInteractiveAt(medals[i].Center), "a choice's medal takes the game's click");
            }
        }
        finally
        {
            window.Close();
        }
    }

    private static void MulliganMedals(double scale)
    {
        var (window, overlay) = SnapshotOverlay(scale, LiveSnapshot.Empty with
        {
            Scene = "GAMEPLAY", InGame = true, HearthstoneRunning = true, GameType = "GT_RANKED", Constructed = MulliganReplay.DeckSample(CardDb.Empty, near: false),
        });
        try
        {
            var medals = PickCards(overlay, "mulligan-bars").ConvertAll(m => OnScreen(m, overlay));
            var step = OverlayViewModel.MulliganRowGameWidth / medals.Count;
            Assert.NotEmpty(medals);
            for (var i = 0; i < medals.Count; i++)
            {
                // The panel's centre is 6 right of the screen's: its default margin.
                Assert.True(Math.Abs(medals[i].Center.X - (966 + ((i - ((medals.Count - 1) / 2.0)) * step))) <= 1.5, $"scale {scale}: medal {i} at {medals[i]}");
                Assert.InRange(medals[i].Bottom, 298, 302);
                Assert.True(overlay.IsInteractiveAt(medals[i].Center), "a mulligan medal is a button");
                Assert.False(overlay.IsInteractiveAt(medals[i].TopLeft + new Point(2, 2)), "the empty corner of a medal's cell takes the game's click");
            }

            var token = OnScreen(Assert.Single(Shown<ValueToken>(overlay, "mulligan-summary")), overlay);
            Assert.InRange(token.Bottom, OverlayViewModel.MulliganSummaryTop, OverlayViewModel.MulliganConfirmTop);
        }
        finally
        {
            window.Close();
        }
    }
}
