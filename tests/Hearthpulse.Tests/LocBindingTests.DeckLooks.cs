using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hearthpulse.Core;
using Hearthpulse.Core.Cards;
using Hearthpulse.Core.Secrets;
using Hearthpulse.Core.Tracking;
using Hearthpulse.UI.Controls;
using Hearthpulse.UI.Overlay;

namespace Hearthpulse.Tests;

/// <summary>The card lists of the Avalonia overlay in every look (the WPF twin: OverlayDeckLooksTests).</summary>
public sealed partial class LocBindingTests
{
    private const string LongDeck = "Жрец тьмы на воскрешениях и очень длинных комбинациях";

    [Theory]
    [InlineData(DeckStyle.List, 1920, 1.0)]
    [InlineData(DeckStyle.List, 1440, 1.0)]
    [InlineData(DeckStyle.Tiles, 1440, 1.0)]
    [InlineData(DeckStyle.Capsules, 1440, 1.0)]
    [InlineData(DeckStyle.List, 1440, 1.4)]
    [InlineData(DeckStyle.Tiles, 1440, 1.4)]
    [InlineData(DeckStyle.Capsules, 1440, 1.4)]
    [InlineData(DeckStyle.List, 1920, 1.6)]
    public void No_row_of_a_long_deck_lies_under_end_turn(DeckStyle look, int width, double scale) => Headless.Run(() => WithDeck(look, width, scale, (window, panels) =>
    {
        var button = new Rect((width / 2) + 545, 448, 120, 97);
        var rows = panels["deck"].GetVisualDescendants().OfType<CardRow>().ToList();
        Assert.Equal(32, rows.Count);
        AssertClear();

        // The list too long for both sides scrolls, and its last row comes into sight
        var scroll = panels["deck"].GetVisualDescendants().OfType<RowScroll>().Single();
        if (scroll.ScrollBarMaximum.Y > 0 && width == 1440)
        {
            scroll.ScrollToEnd();
            SettleDeck(window);
            AssertClear();
            Assert.True(rows[^1].Bounds.Height > 0);
        }

        void AssertClear()
        {
            foreach (var row in rows.Where(r => r.Bounds.Height > 0))
            {
                var at = new Rect(row.Bounds.Size).TransformToAABB(row.TransformToVisual(window)!.Value).Deflate(0.5);
                Assert.False(at.Intersects(button), $"{row.Row?.Name}: {at}");
            }
        }
    }));

    [Theory]
    [InlineData(DeckStyle.List)]
    [InlineData(DeckStyle.Tiles)]
    [InlineData(DeckStyle.Capsules)]
    public void Only_the_list_has_a_panel_behind_it(DeckStyle look) => Headless.Run(() => WithDeck(look, 1920, 1, (_, panels) =>
    {
        foreach (var id in new[] { "deck", "opponent" })
        {
            var plate = ((Control)panels[id].Content!).GetVisualDescendants().OfType<Border>().First(b => b.Classes.Contains("overlayCard"));
            Assert.Equal(look == DeckStyle.List, plate.Background is not null);
            Assert.Equal(look == DeckStyle.List, plate.BorderThickness.Left > 0);
        }
    }));

    /// <summary>On a narrow screen End Turn stands in the list: each part is a whole plate, and its rows keep clear of its edge.</summary>
    [Theory]
    [InlineData(DeckStyle.List, 1440, true)]
    [InlineData(DeckStyle.List, 1920, false)]
    [InlineData(DeckStyle.Tiles, 1440, false)]
    public void End_turn_breaks_the_list_into_two_whole_plates(DeckStyle look, int width, bool broken) => Headless.Run(() => WithDeck(look, width, 1, (_, panels) =>
    {
        var content = (Control)panels["deck"].Content!;
        var at = content.GetValue(CardList.BreakProperty);
        Assert.Equal(broken, !at.IsNone);
        Assert.Single(content.GetVisualDescendants().OfType<PlateBreak>());
        if (!broken)
        {
            return;
        }

        var plates = PlateBreak.Plates(content.Bounds.Size, at);
        Assert.NotNull(content.Clip);
        foreach (var row in content.GetVisualDescendants().OfType<CardRow>().Where(r => r.Bounds.Height > 0))
        {
            var box = new Rect(row.Bounds.Size).TransformToAABB(row.TransformToVisual(content)!.Value);
            Assert.Contains(plates, p => box.Top >= p.Top + 6 && box.Bottom <= p.Bottom - 6);
        }
    }));

    /// <summary>A long game under a large overlay: the opponent's rows get lower and stay on the screen, all in sight.</summary>
    [Theory]
    [InlineData(DeckStyle.List)]
    [InlineData(DeckStyle.Tiles)]
    [InlineData(DeckStyle.Capsules)]
    public void The_opponents_long_list_stays_on_the_screen(DeckStyle look) => Headless.Run(() => WithDeck(look, 1440, 1.4, (window, panels) =>
    {
        var panel = panels["opponent"];
        Assert.InRange(new Rect(panel.Bounds.Size).TransformToAABB(panel.TransformToVisual(window)!.Value).Bottom, 900, 1080);
        Assert.Equal(0, panel.GetVisualDescendants().OfType<RowScroll>().Single().ScrollBarMaximum.Y);
        Assert.All(panel.GetVisualDescendants().OfType<CardRow>(), row => Assert.True(row.Bounds.Height >= CardRowLayout.MinHeight));
    }));

    /// <summary>The numbers over the opponent's list keep their room when they grow, also while the list is fitted to a smaller screen.</summary>
    [Theory]
    [InlineData(1.0, 1920)]
    [InlineData(1.4, 1920)]
    [InlineData(1.4, 1440)]
    public void The_opponents_numbers_are_whole_after_they_grow(double scale, int width) => Headless.Run(() => WithDeck(DeckStyle.List, 1920, 1, (window, panels) =>
    {
        var view = window.GetVisualDescendants().OfType<OverlayView>().Single();
        var model = (OverlayViewModel)view.DataContext!;
        view.Settings.OverlayScale = scale;
        model.Update(LiveSnapshot.Empty with
        {
            Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED", Constructed = Deck() with { OpponentHandCount = 10, OpponentDeckCount = 9 },
        }, CardDb.Empty, view.Settings, null);
        window.Width = width;
        view.Fit(width, 1080);
        for (var tick = 0; tick < 5; tick++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        var numbers = panels["opponent"].GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is "10" or "9").ToList();
        Assert.Equal(2, numbers.Count);
        Assert.All(numbers, n => Assert.True(Math.Abs(n.Bounds.Width - n.TextLayout.Width) < 1.5, $"{n.Text}: {n.Bounds.Width} for {n.TextLayout.Width}, wants {n.DesiredSize.Width}"));
    }));

    [Fact]
    public void A_long_deck_name_is_cut_in_the_header_and_whole_in_its_tip() => Headless.Run(() =>
    {
        WithDeck(DeckStyle.List, 1920, 1, (_, panels) =>
        {
            var title = panels["deck"].GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "DeckTitle");
            Assert.Equal((LongDeck, LongDeck, Avalonia.Media.TextTrimming.CharacterEllipsis), (title.Text, CardPreview.GetCaption(title), title.TextTrimming));
            Assert.True(title.Bounds.Width <= 260);
        });
        WithDeck(DeckStyle.Tiles, 1920, 1, (_, panels) =>
        {
            var tile = panels["deck"].GetVisualDescendants().OfType<OutlinedText>().Single(t => t.Name == "DeckTileTitle");
            Assert.Equal((LongDeck, 2), (tile.Text, tile.Lines));
            Assert.InRange(tile.Bounds.Height, tile.Size * 2, tile.Size * 3);
            Assert.Contains(LongDeck, CardPreview.GetCaption((Control)tile.Parent!)!, StringComparison.Ordinal);
        });
    });

    /// <summary>The mouse on a row lights it, on a Secret's ring shows the card; the click crosses the Secret out.</summary>
    [Fact]
    public void A_row_and_a_secret_ring_answer_the_mouse() => Headless.Run(() => WithDeck(DeckStyle.Capsules, 1920, 1, (window, panels) =>
    {
        var row = panels["deck"].GetVisualDescendants().OfType<CardRow>().First();
        window.MouseMove(row.TranslatePoint(new Point(40, row.Bounds.Height / 2), window)!.Value);
        Assert.True(row.Lit);

        var ring = panels["secrets"].GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && CardPreview.GetCardId(b) == "EX1_287");
        Assert.True(OverlayHit.GetInteractive(ring));
        var crossed = string.Empty;
        ((OverlayViewModel)panels["secrets"].DataContext!).SecretToggleRequested += key => crossed = key;
        var middle = ring.TranslatePoint(new Point(26, 26), window)!.Value;
        window.MouseMove(middle);
        Assert.False(row.Lit);
        window.MouseDown(middle, Avalonia.Input.MouseButton.Left);
        window.MouseUp(middle, Avalonia.Input.MouseButton.Left);
        Assert.Equal("EX1_287", crossed);
    }));

    private static void WithDeck(DeckStyle look, int width, double scale, Action<Window, Dictionary<string, MovablePanel>> check)
    {
        var theme = Theme();
        var window = new Window { Width = width, Height = 1080 };
        window.Resources["UiFont"] = Avalonia.Media.FontFamily.Default;
        try
        {
            var settings = new AppSettings { OverlayScale = scale, DeckStyle = look };
            var model = new OverlayViewModel();
            var view = new OverlayView { DataContext = model, Settings = settings };
            model.Update(LiveSnapshot.Empty with { Scene = "GAMEPLAY", HearthstoneRunning = true, InGame = true, GameType = "GT_RANKED", Constructed = Deck() }, CardDb.Empty, settings, null);
            window.Content = view;
            window.Show();
            view.Fit(width, 1080);
            SettleDeck(window);
            check(window, view.GetVisualDescendants().OfType<MovablePanel>().ToDictionary(p => p.Id));
        }
        finally
        {
            window.Close();
            Application.Current!.Styles.Remove(theme);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static ConstructedView Deck()
    {
        var cards = Enumerable.Range(0, 32).Select(i => new DeckCardRow($"X_{i}", $"{LongName} {i}", i / 3, i % 3, 2, "RARE", 0.1, false)).ToList();
        return new ConstructedView(5, LongDeck, true, "HERO_09", "PRIEST", "HERO_08", "MAGE", null, cards, 18, 4,
            [.. Enumerable.Range(0, 21).Select(i => new PlayedCard($"P_{i}", $"Ледяная стрела {i}", i / 3, 1, 1 + i, false))], [], 14, 3, 1, null, null)
        {
            Secrets = new SecretsView([new SecretSlot(70, "MAGE", 3, 3, null, null, 1)], [new SecretRow("EX1_287", "EX1_287", "Антимагия", 3, "MAGE", 1, false, false)]),
        };
    }

    /// <summary>The panels take their height and go round the button after a layout pass, so there are a few.</summary>
    private static void SettleDeck(Window window)
    {
        for (var pass = 0; pass < 4; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
        }
    }
}
